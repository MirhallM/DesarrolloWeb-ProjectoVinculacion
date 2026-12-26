using backend.Auth;
using backend.Catalog;
using backend.Data;
using backend.Data.Entities;
using backend.Sync;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Controllers;

/// <summary>
/// Consulta administrativa del inventario completo, categorías con conteos y resumen de cobertura (US-17).
/// Expone código <c>CVE_ART</c>, descripción original de Aspel y existencia únicamente a cuentas con rol <c>Admin</c>.
/// </summary>
[ApiController]
[Route("api/admin/products")]
[RequireAdminPermission(AppPermissions.AdminAccess)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminProductsController(
    AppDbContext db,
    IOptions<SyncOptions> syncOptions,
    TimeProvider clock) : ControllerBase
{
    private const string PrivateNoStore = "private, no-store";

    /// <summary>
    /// Lista paginada de productos del inventario (visibles y ocultos), con búsqueda por nombre, descripción Aspel o código <c>CVE_ART</c>.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<AdminProductDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetProducts(
        [FromQuery] int page = PublicCatalogQueries.DefaultPage,
        [FromQuery] int pageSize = PublicCatalogQueries.DefaultPageSize,
        [FromQuery] string? search = null,
        [FromQuery] string? category = null,
        [FromQuery] string? visibility = null,
        [FromQuery] bool? hasImage = null,
        [FromQuery] bool? available = null,
        [FromQuery] bool? featured = null,
        [FromQuery] string? sort = null,
        [FromQuery] string? order = null,
        CancellationToken ct = default)
    {
        Response.Headers.CacheControl = PrivateNoStore;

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

        if (!AdminProductSearch.TryNormalizeSearch(search, out var normalizedSearch, out var searchError))
        {
            ModelState.AddModelError(nameof(search), searchError!);
        }

        if (!AdminProductSearch.TryParseVisibility(visibility, out var visibilityFilter, out var visibilityError))
        {
            ModelState.AddModelError(nameof(visibility), visibilityError!);
        }

        if (!AdminProductSearch.TryNormalizeSort(
                sort,
                order,
                normalizedSearch.HasSearch,
                out var normalizedSort,
                out var descending,
                out var sortError,
                out var orderError))
        {
            if (sortError is not null)
            {
                ModelState.AddModelError(nameof(sort), sortError);
            }

            if (orderError is not null)
            {
                ModelState.AddModelError(nameof(order), orderError);
            }
        }

        Guid? categoryId = null;
        if (!string.IsNullOrWhiteSpace(category))
        {
            var normalizedSlug = category.Trim().ToLowerInvariant();
            categoryId = await db.Categories
                .AsNoTracking()
                .Where(c => c.Slug == normalizedSlug)
                .Select(c => (Guid?)c.Id)
                .SingleOrDefaultAsync(ct);

            if (categoryId is null)
            {
                ModelState.AddModelError(nameof(category), $"No existe la categoría '{normalizedSlug}'.");
            }
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var images = db.ProductImages.AsNoTracking();
        var filtered = db.Products
            .AsNoTracking()
            .ApplyAdminFilters(
                images,
                categoryId,
                visibilityFilter,
                hasImage,
                available,
                normalizedSearch);

        var featuredRows = db.FeaturedProducts.AsNoTracking();
        if (featured is { } onlyFeatured)
        {
            filtered = filtered.WhereFeatured(featuredRows, onlyFeatured);
        }

        var totalCount = await filtered.CountAsync(ct);

        // Con featured=true y sin orden explícito ni búsqueda, se muestran en el orden de la página principal.
        var ordered = featured is true && sort is null && !normalizedSearch.HasSearch
            ? filtered.OrderByFeaturedPosition(featuredRows)
            : filtered.ApplyAdminSort(normalizedSort, descending, normalizedSearch);

        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ProjectToAdminDto(images)
            .ToListAsync(ct);

        return Ok(new PagedResult<AdminProductDto>(items, page, pageSize, totalCount));
    }

    /// <summary>
    /// Detalle administrativo completo de un producto por Id (incluyendo productos ocultos o inactivos).
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<AdminProductDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProductById(Guid id, CancellationToken ct = default)
    {
        Response.Headers.CacheControl = PrivateNoStore;

        var product = await db.Products
            .AsNoTracking()
            .Where(p => p.Id == id)
            .ProjectToAdminDto(db.ProductImages.AsNoTracking())
            .SingleOrDefaultAsync(ct);

        if (product is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Producto no encontrado",
                detail: $"No existe un producto registrado con id '{id}'.");
        }

        return Ok(product);
    }

    /// <summary>
    /// Lista las categorías con sus conteos totales y visibles exclusivos para el panel administrativo.
    /// </summary>
    [HttpGet("categories")]
    [ProducesResponseType<IReadOnlyList<AdminCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminCategoryDto>>> GetCategories(CancellationToken ct = default)
    {
        Response.Headers.CacheControl = PrivateNoStore;

        var allProducts = db.Products.AsNoTracking();
        var visibleProducts = db.Products.AsNoTracking().WhereVisible();

        var categories = await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Id == Category.OthersId ? 1 : 0)
            .ThenBy(c => c.Position)
            .ThenBy(c => c.Name)
            .Select(c => new AdminCategoryDto(
                c.Slug,
                c.Name,
                allProducts.Count(p => p.CategoryId == c.Id),
                visibleProducts.Count(p => p.CategoryId == c.Id)))
            .ToListAsync(ct);

        return Ok(categories);
    }

    /// <summary>
    /// Resumen ejecutivo del catálogo sincronizado, cobertura de imágenes y estado de última sincronización.
    /// </summary>
    [HttpGet("summary")]
    [ProducesResponseType<AdminCatalogSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminCatalogSummaryDto>> GetSummary(CancellationToken ct = default)
    {
        Response.Headers.CacheControl = PrivateNoStore;

        var totalProducts = await db.Products.AsNoTracking().CountAsync(ct);
        var visibleProducts = await db.Products.AsNoTracking().WhereVisible().CountAsync(ct);
        var outOfStockVisibleProducts = await db.Products
            .AsNoTracking()
            .WhereVisible()
            .CountAsync(p => p.Stock <= 0m, ct);
        var productsWithImage = await db.ProductImages.AsNoTracking().CountAsync(ct);

        var lastSyncedAt = await db.SyncRuns
            .AsNoTracking()
            .GetLastSuccessfulSyncUtcAsync(ct);

        var freshness = CatalogFreshness.Evaluate(
            lastSyncedAt,
            clock.GetUtcNow().UtcDateTime,
            syncOptions.Value.StaleAfterMinutes);

        return Ok(new AdminCatalogSummaryDto(
            TotalProducts: totalProducts,
            VisibleProducts: visibleProducts,
            HiddenProducts: Math.Max(0, totalProducts - visibleProducts),
            OutOfStockVisibleProducts: outOfStockVisibleProducts,
            ProductsWithImage: productsWithImage,
            ProductsWithoutImage: Math.Max(0, totalProducts - productsWithImage),
            LastSyncedAt: freshness.LastSyncedAt,
            IsSyncStale: freshness.IsStale));
    }
}
