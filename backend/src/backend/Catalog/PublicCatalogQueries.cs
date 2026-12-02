using backend.Data.Entities;
using backend.Images;
using Microsoft.EntityFrameworkCore;

namespace backend.Catalog;

/// <summary>
/// Consultas y reglas compartidas del catálogo público.
/// Centraliza el predicado de visibilidad para garantizar consistencia entre
/// /api/products, /api/products/{id}, la imagen pública y /api/favorites.
/// </summary>
public static class PublicCatalogQueries
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 24;
    public const int MaxPageSize = 100;
    public const decimal MaxPublicPrice = 100_000m;

    /// <summary>
    /// Filtra únicamente los productos visibles según docs/business-rules.md (sección 2):
    /// activo, 0 &lt; precio público &lt; 100 000 y nombre para mostrar no vacío.
    /// </summary>
    public static IQueryable<Product> WhereVisible(this IQueryable<Product> products) =>
        products.Where(p =>
            p.IsActive
            && p.PublicPrice > 0m
            && p.PublicPrice < MaxPublicPrice
            && p.DisplayName.Trim() != "");

    /// <summary>
    /// Aplica los filtros de US-11 sobre una consulta que ya pasó por <see cref="WhereVisible"/>.
    /// La búsqueda exige que cada palabra aparezca en el nombre, sin distinguir mayúsculas ni acentos, con la misma
    /// expresión del índice ix_products_display_name_search (GIN de trigramas sobre public.f_unaccent(display_name)).
    /// </summary>
    public static IQueryable<Product> ApplyFilters(
        this IQueryable<Product> products,
        Guid? categoryId,
        bool? available,
        NormalizedSearch search)
    {
        if (categoryId is { } id)
        {
            products = products.Where(p => p.CategoryId == id);
        }

        if (available is true)
        {
            products = products.Where(p => p.Stock > 0m);
        }
        else if (available is false)
        {
            products = products.Where(p => p.Stock <= 0m);
        }

        foreach (var term in search.Terms)
        {
            var pattern = CatalogSearch.ToContainsPattern(term);
            products = products.Where(p =>
                EF.Functions.ILike(CatalogSearch.Unaccent(p.DisplayName), CatalogSearch.Unaccent(pattern), "\\"));
        }

        return products;
    }

    /// <summary>
    /// Ordena por relevancia: similitud de trigramas (pg_trgm) entre la búsqueda y el nombre, con desempate por nombre.
    /// </summary>
    public static IQueryable<Product> ApplyRelevanceSort(this IQueryable<Product> products, string searchText) =>
        products
            .OrderByDescending(p => CatalogSearch.Similarity(
                CatalogSearch.Unaccent(searchText), CatalogSearch.Unaccent(p.DisplayName)))
            .ThenBy(p => p.DisplayName)
            .ThenBy(p => p.Id);

    /// <summary>
    /// Aplica el ordenamiento cerrado permitido por US-08 (name o price, asc o desc)
    /// con desempate determinístico para mantener paginación estable.
    /// </summary>
    public static IQueryable<Product> ApplyPublicSort(
        this IQueryable<Product> products,
        string sort,
        bool descending) =>
        (sort, descending) switch
        {
            ("price", false) => products.OrderBy(p => p.PublicPrice).ThenBy(p => p.DisplayName).ThenBy(p => p.Id),
            ("price", true) => products.OrderByDescending(p => p.PublicPrice).ThenBy(p => p.DisplayName).ThenBy(p => p.Id),
            ("name", true) => products.OrderByDescending(p => p.DisplayName).ThenBy(p => p.Id),
            _ => products.OrderBy(p => p.DisplayName).ThenBy(p => p.Id),
        };

    /// <summary>
    /// Proyecta exclusivamente los campos públicos del producto haciendo LEFT JOIN con los metadatos de la imagen
    /// (nunca con sus bytes). Debe ser la última proyección: la URL se arma en memoria con <see cref="ProductImageUrls"/>.
    /// </summary>
    public static IQueryable<PublicProductDto> ProjectToPublicDto(
        this IQueryable<Product> products,
        IQueryable<ProductImage> images) =>
        from p in products
        join img in images on p.Id equals img.ProductId into productImages
        from img in productImages.DefaultIfEmpty()
        select new PublicProductDto(
            p.Id,
            p.DisplayName,
            Math.Round(p.PublicPrice, 2),
            p.Stock > 0m,
            new PublicCategoryRefDto(p.Category.Slug, p.Category.Name),
            img != null ? ProductImageUrls.Build(p.Id, img.ContentSha256) : null,
            img != null ? img.AltText : null);
}
