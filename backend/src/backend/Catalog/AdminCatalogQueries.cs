using System.Linq.Expressions;
using System.Reflection;
using backend.Data.Entities;
using backend.Images;
using Microsoft.EntityFrameworkCore;

namespace backend.Catalog;

/// <summary>
/// Consultas compartidas del catálogo administrativo (US-17).
/// Abarca todos los productos sincronizados (incluidos ocultos e inactivos), permite buscar por nombre,
/// descripción original de Aspel o código <c>CVE_ART</c>, y proyecta los campos internos exclusivos del panel.
/// </summary>
public static class AdminCatalogQueries
{
    private static readonly MethodInfo EfFunctionsILikeWithEscapeMethod =
        typeof(NpgsqlDbFunctionsExtensions).GetMethod(
            nameof(NpgsqlDbFunctionsExtensions.ILike),
            [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    private static readonly MethodInfo CatalogUnaccentMethod =
        typeof(CatalogSearch).GetMethod(
            nameof(CatalogSearch.Unaccent),
            [typeof(string)])!;

    /// <summary>
    /// Complemento exacto de <see cref="PublicCatalogQueries.WhereVisible"/>: productos excluidos del catálogo público.
    /// </summary>
    public static IQueryable<Product> WhereHidden(this IQueryable<Product> products) =>
        products.Where(p =>
            !p.IsActive
            || p.PublicPrice <= 0m
            || p.PublicPrice >= PublicCatalogQueries.MaxPublicPrice
            || p.DisplayName.Trim() == "");

    /// <summary>
    /// Aplica los filtros administrativos de categoría, visibilidad pública, existencia de imagen, stock y texto de búsqueda.
    /// </summary>
    public static IQueryable<Product> ApplyAdminFilters(
        this IQueryable<Product> products,
        IQueryable<ProductImage> images,
        Guid? categoryId,
        AdminVisibilityFilter visibility,
        bool? hasImage,
        bool? available,
        AdminNormalizedSearch search)
    {
        if (categoryId is { } id)
        {
            products = products.Where(p => p.CategoryId == id);
        }

        products = visibility switch
        {
            AdminVisibilityFilter.Visible => products.WhereVisible(),
            AdminVisibilityFilter.Hidden => products.WhereHidden(),
            _ => products,
        };

        if (hasImage is true)
        {
            products = products.Where(p => images.Any(img => img.ProductId == p.Id));
        }
        else if (hasImage is false)
        {
            products = products.Where(p => !images.Any(img => img.ProductId == p.Id));
        }

        if (available is true)
        {
            products = products.Where(p => p.Stock > 0m);
        }
        else if (available is false)
        {
            products = products.Where(p => p.Stock <= 0m);
        }

        if (search.HasSearch)
        {
            products = products.Where(BuildSearchPredicate(search));
        }

        return products;
    }

    /// <summary>
    /// Construye la expresión traducible a SQL para buscar por código <c>CVE_ART</c> o por todas las palabras
    /// tanto en <c>display_name</c> como en la descripción cruda <c>description</c> sin distinguir acentos ni mayúsculas.
    /// </summary>
    public static Expression<Func<Product, bool>> BuildSearchPredicate(AdminNormalizedSearch search)
    {
        var param = Expression.Parameter(typeof(Product), "p");
        var efFunctions = Expression.Property(null, typeof(EF), nameof(EF.Functions));
        var escapeChar = Expression.Constant("\\");

        var codeProp = Expression.Property(param, nameof(Product.Code));
        var displayNameProp = Expression.Property(param, nameof(Product.DisplayName));
        var descriptionProp = Expression.Property(param, nameof(Product.Description));

        // 1. Coincidencia por código de artículo (CVE_ART), incluyendo códigos con espacios al inicio.
        var codeMatch = Expression.Call(
            EfFunctionsILikeWithEscapeMethod,
            efFunctions,
            codeProp,
            Expression.Constant(search.CodeContainsPattern),
            escapeChar);

        // 2. Coincidencia de todas las palabras en display_name o description (sin acentos ni mayúsculas).
        Expression? allTermsMatch = null;
        var unaccentDisplayName = Expression.Call(CatalogUnaccentMethod, displayNameProp);
        var unaccentDescription = Expression.Call(CatalogUnaccentMethod, descriptionProp);

        foreach (var escapedTerm in search.Terms)
        {
            var patternExpr = Expression.Call(
                CatalogUnaccentMethod,
                Expression.Constant(CatalogSearch.ToContainsPattern(escapedTerm)));

            var inDisplayName = Expression.Call(
                EfFunctionsILikeWithEscapeMethod,
                efFunctions,
                unaccentDisplayName,
                patternExpr,
                escapeChar);

            var inDescription = Expression.Call(
                EfFunctionsILikeWithEscapeMethod,
                efFunctions,
                unaccentDescription,
                patternExpr,
                escapeChar);

            var termMatch = Expression.OrElse(inDisplayName, inDescription);
            allTermsMatch = allTermsMatch is null
                ? termMatch
                : Expression.AndAlso(allTermsMatch, termMatch);
        }

        var body = allTermsMatch is null
            ? (Expression)codeMatch
            : Expression.OrElse(codeMatch, allTermsMatch);

        return Expression.Lambda<Func<Product, bool>>(body, param);
    }

    /// <summary>
    /// Filtra por pertenencia a <c>featured_products</c> (activos e inactivos): <c>true</c> deja solo los destacados
    /// y <c>false</c> los excluye.
    /// </summary>
    public static IQueryable<Product> WhereFeatured(
        this IQueryable<Product> products,
        IQueryable<FeaturedProduct> featured,
        bool isFeatured) =>
        isFeatured
            ? products.Where(p => featured.Any(f => f.ProductId == p.Id))
            : products.Where(p => !featured.Any(f => f.ProductId == p.Id));

    /// <summary>
    /// Ordena destacados como en la página principal: primero los activos por <c>position</c>, después los inactivos.
    /// </summary>
    public static IQueryable<Product> OrderByFeaturedPosition(
        this IQueryable<Product> products,
        IQueryable<FeaturedProduct> featured) =>
        products
            .OrderBy(p => featured.Where(f => f.ProductId == p.Id).Select(f => f.IsActive ? 0 : 1).FirstOrDefault())
            .ThenBy(p => featured.Where(f => f.ProductId == p.Id).Select(f => f.Position).FirstOrDefault())
            .ThenBy(p => p.DisplayName)
            .ThenBy(p => p.Id);

    /// <summary>
    /// Ordena los resultados administrativos priorizando coincidencias exactas de código <c>CVE_ART</c> cuando se ordena por relevancia.
    /// </summary>
    public static IQueryable<Product> ApplyAdminSort(
        this IQueryable<Product> products,
        string sort,
        bool descending,
        AdminNormalizedSearch search)
    {
        if (sort == "relevance" && search.HasSearch)
        {
            var rawText = search.RawText;
            var collapsed = search.CollapsedText;
            var codePrefix = search.CodePrefixPattern;
            var codeContains = search.CodeContainsPattern;

            return products
                .OrderBy(p =>
                    p.Code == rawText ? 0 :
                    p.Code.Trim() == collapsed ? 1 :
                    EF.Functions.ILike(p.Code, codePrefix, "\\") ? 2 :
                    EF.Functions.ILike(p.Code, codeContains, "\\") ? 3 : 4)
                .ThenByDescending(p => CatalogSearch.Similarity(
                    CatalogSearch.Unaccent(collapsed),
                    CatalogSearch.Unaccent(p.DisplayName)))
                .ThenBy(p => p.DisplayName)
                .ThenBy(p => p.Code)
                .ThenBy(p => p.Id);
        }

        return (sort, descending) switch
        {
            ("code", false) => products.OrderBy(p => p.Code).ThenBy(p => p.Id),
            ("code", true) => products.OrderByDescending(p => p.Code).ThenBy(p => p.Id),
            ("price", false) => products.OrderBy(p => p.PublicPrice).ThenBy(p => p.DisplayName).ThenBy(p => p.Id),
            ("price", true) => products.OrderByDescending(p => p.PublicPrice).ThenBy(p => p.DisplayName).ThenBy(p => p.Id),
            ("stock", false) => products.OrderBy(p => p.Stock).ThenBy(p => p.DisplayName).ThenBy(p => p.Id),
            ("stock", true) => products.OrderByDescending(p => p.Stock).ThenBy(p => p.DisplayName).ThenBy(p => p.Id),
            ("synced", false) => products.OrderBy(p => p.SyncedAt).ThenBy(p => p.Code).ThenBy(p => p.Id),
            ("synced", true) => products.OrderByDescending(p => p.SyncedAt).ThenBy(p => p.Code).ThenBy(p => p.Id),
            ("name", true) => products
                .OrderBy(p => p.DisplayName == "" ? 1 : 0)
                .ThenByDescending(p => p.DisplayName)
                .ThenByDescending(p => p.Description)
                .ThenBy(p => p.Code)
                .ThenBy(p => p.Id),
            _ => products
                .OrderBy(p => p.DisplayName == "" ? 1 : 0)
                .ThenBy(p => p.DisplayName)
                .ThenBy(p => p.Description)
                .ThenBy(p => p.Code)
                .ThenBy(p => p.Id),
        };
    }

    /// <summary>
    /// Proyecta el producto completo para administración haciendo LEFT JOIN únicamente con metadatos de <c>product_images</c>.
    /// </summary>
    public static IQueryable<AdminProductDto> ProjectToAdminDto(
        this IQueryable<Product> products,
        IQueryable<ProductImage> images) =>
        from p in products
        join img in images on p.Id equals img.ProductId into productImages
        from img in productImages.DefaultIfEmpty()
        let isVisible =
            p.IsActive
            && p.PublicPrice > 0m
            && p.PublicPrice < PublicCatalogQueries.MaxPublicPrice
            && p.DisplayName.Trim() != ""
        let visibilityStatus =
            !p.IsActive ? AdminProductVisibilityStatuses.Inactive :
            p.PublicPrice <= 0m ? AdminProductVisibilityStatuses.MissingPrice :
            p.PublicPrice >= PublicCatalogQueries.MaxPublicPrice ? AdminProductVisibilityStatuses.SuspiciousPrice :
            p.DisplayName.Trim() == "" ? AdminProductVisibilityStatuses.EmptyName :
            AdminProductVisibilityStatuses.Visible
        select new AdminProductDto(
            p.Id,
            p.Code,
            p.Description,
            p.DisplayName,
            new PublicCategoryRefDto(p.Category.Slug, p.Category.Name),
            Math.Round(p.PublicPrice, 2),
            p.Stock,
            p.IsActive,
            isVisible,
            visibilityStatus,
            img != null
                ? new AdminProductImageSummaryDto(
                    ProductImageUrls.BuildAdminContent(p.Id, img.ContentSha256),
                    isVisible ? ProductImageUrls.Build(p.Id, img.ContentSha256) : null,
                    img.AltText,
                    img.Width,
                    img.Height,
                    img.FileSizeBytes,
                    img.MimeType,
                    img.UpdatedAt)
                : null,
            p.SyncedAt);
}
