using backend.Catalog;
using backend.Data;
using backend.Images;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace backend.Controllers;

/// <summary>
/// Endpoints públicos de consulta del catálogo de productos (US-08).
/// </summary>
[ApiController]
[Route("api/products")]
public sealed class ProductsController(AppDbContext db) : ControllerBase
{
    /// <summary>
    /// Lista paginada de productos visibles del catálogo.
    /// </summary>
    /// <param name="page">Número de página (>= 1). Por defecto 1.</param>
    /// <param name="pageSize">Cantidad por página (1 a 100). Por defecto 24.</param>
    /// <param name="sort">name (por defecto sin búsqueda), price o relevance (por defecto con búsqueda).</param>
    /// <param name="order">Dirección de ordenamiento permitida: asc (por defecto) o desc.</param>
    /// <param name="search">Texto a buscar en el nombre (sin mayúsculas ni acentos; cada palabra debe aparecer). Menos de 2 caracteres se ignora; máximo 100 caracteres y 6 palabras.</param>
    /// <param name="category">Slug de la categoría. Un slug inexistente responde 400.</param>
    /// <param name="available">true: solo disponibles; false: solo agotados; omitido: todos.</param>
    [HttpGet]
    [ProducesResponseType<PagedResult<PublicProductDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetProducts(
        [FromQuery] int page = PublicCatalogQueries.DefaultPage,
        [FromQuery] int pageSize = PublicCatalogQueries.DefaultPageSize,
        [FromQuery] string? sort = null,
        [FromQuery] string? order = null,
        [FromQuery] string? search = null,
        [FromQuery] string? category = null,
        [FromQuery] bool? available = null,
        CancellationToken ct = default)
    {
        if (page < 1)
        {
            ModelState.AddModelError(nameof(page), "El parámetro 'page' debe ser mayor o igual a 1.");
        }

        if (pageSize < 1 || pageSize > PublicCatalogQueries.MaxPageSize)
        {
            ModelState.AddModelError(
                nameof(pageSize),
                $"El parámetro 'pageSize' debe estar entre 1 y {PublicCatalogQueries.MaxPageSize}.");
        }

        if (!CatalogSearch.TryNormalize(search, out var normalizedSearch, out var searchError))
        {
            ModelState.AddModelError(nameof(search), searchError!);
        }

        // Si el cliente envía ?sort= vacío, MVC enlaza null; se distingue de omitir el parámetro usando Request.Query.
        // Sin 'sort': relevancia si hay búsqueda; si no, por nombre.
        var sortOmitted = sort is null && !Request.Query.ContainsKey(nameof(sort));
        var effectiveSort = sort ?? (sortOmitted ? (normalizedSearch.HasSearch ? "relevance" : "name") : string.Empty);
        var normalizedSort = effectiveSort.Trim().ToLowerInvariant();
        if (normalizedSort is not ("name" or "price" or "relevance"))
        {
            ModelState.AddModelError(nameof(sort), "El parámetro 'sort' solo admite 'name', 'price' o 'relevance'.");
        }
        else if (normalizedSort == "relevance" && !normalizedSearch.HasSearch && ModelState.IsValid)
        {
            ModelState.AddModelError(nameof(sort), "El orden 'relevance' requiere un parámetro 'search' de al menos 2 caracteres.");
        }

        var orderOmitted = order is null && !Request.Query.ContainsKey(nameof(order));
        var effectiveOrder = order ?? (orderOmitted ? "asc" : string.Empty);
        var normalizedOrder = effectiveOrder.Trim().ToLowerInvariant();
        if (normalizedOrder is not ("asc" or "desc"))
        {
            ModelState.AddModelError(nameof(order), "El parámetro 'order' solo admite 'asc' o 'desc'.");
        }
        else if (normalizedSort == "relevance" && !orderOmitted && normalizedOrder != "desc")
        {
            ModelState.AddModelError(nameof(order), "El orden 'relevance' solo admite order=desc (o sin 'order').");
        }

        // Un slug inexistente es un error del cliente (400), no una lista vacía: ver docs/architecture.md.
        Guid? categoryId = null;
        if (category is not null && ModelState.IsValid)
        {
            var slug = category.Trim().ToLowerInvariant();
            categoryId = await db.Categories
                .AsNoTracking()
                .Where(c => c.Slug == slug)
                .Select(c => (Guid?)c.Id)
                .SingleOrDefaultAsync(ct);

            if (categoryId is null)
            {
                ModelState.AddModelError(nameof(category), $"No existe la categoría '{slug}'.");
            }
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var visibleProducts = db.Products.AsNoTracking().WhereVisible().ApplyFilters(categoryId, available, normalizedSearch);

        var totalCount = await visibleProducts.CountAsync(ct);

        var sorted = normalizedSort == "relevance"
            ? visibleProducts.ApplyRelevanceSort(normalizedSearch.Text)
            : visibleProducts.ApplyPublicSort(normalizedSort, descending: normalizedOrder == "desc");

        var items = await sorted
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ProjectToPublicDto(db.ProductImages.AsNoTracking())
            .ToListAsync(ct);

        return Ok(new PagedResult<PublicProductDto>(items, page, pageSize, totalCount));
    }

    /// <summary>
    /// Detalle público de un producto visible por su Id.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<PublicProductDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProductById(Guid id, CancellationToken ct = default)
    {
        var product = await db.Products
            .AsNoTracking()
            .WhereVisible()
            .Where(p => p.Id == id)
            .ProjectToPublicDto(db.ProductImages.AsNoTracking())
            .SingleOrDefaultAsync(ct);

        if (product is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Producto no encontrado",
                detail: $"No existe un producto visible con id '{id}'.");
        }

        return Ok(product);
    }

    /// <summary>
    /// Imagen pública de un producto visible (US-16), en la URL que devuelve <c>imageUrl</c>. La URL lleva el SHA-256 de
    /// la imagen: si la imagen cambia, cambia la URL, así que la respuesta se guarda en caché un año sin revalidar.
    /// Una versión que ya no es la actual, o un producto oculto, responden 404.
    /// </summary>
    [HttpGet("{id:guid}/image/{version}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProductImage(
        Guid id,
        string version,
        [FromServices] ProductImageService images,
        CancellationToken ct = default)
    {
        if (!ProductImageUrls.IsValidSha256(version) || !await images.IsPublicImageCurrentAsync(id, version, ct))
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Imagen no encontrada",
                detail: "La imagen no existe o ya no es la actual.");
        }

        var etag = new EntityTagHeaderValue($"\"{version}\"");
        ImageResponseHeaders.Apply(Response, ImageResponseHeaders.PublicImmutableCacheControl);
        Response.Headers.ETag = etag.ToString();

        // El ETag es la versión de la URL: si el navegador ya la tiene, no hace falta leer los bytes.
        if (Request.GetTypedHeaders().IfNoneMatch.Any(tag => tag.Compare(etag, useStrongComparison: false) || tag.Equals(EntityTagHeaderValue.Any)))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var content = await images.GetContentAsync(id, ct);
        if (content is null || content.ContentSha256 != version)
        {
            // Se reemplazó o quitó entre las dos consultas.
            Response.Headers.Remove(HeaderNames.ETag);
            Response.Headers.CacheControl = "no-store";
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Imagen no encontrada",
                detail: "La imagen no existe o ya no es la actual.");
        }

        return File(content.Content, content.MimeType);
    }
}
