namespace backend.Catalog;

/// <summary>
/// Motivo de visibilidad o exclusión de un producto respecto al catálogo público (docs/business-rules.md, sección 2).
/// Solo se expone en rutas administrativas (<c>/api/admin/*</c>).
/// </summary>
public static class AdminProductVisibilityStatuses
{
    public const string Visible = "visible";
    public const string Inactive = "inactive";
    public const string MissingPrice = "missing_price";
    public const string SuspiciousPrice = "suspicious_price";
    public const string EmptyName = "empty_name";

    public static string Resolve(bool isActive, decimal publicPrice, string displayName)
    {
        if (!isActive)
        {
            return Inactive;
        }

        if (publicPrice <= 0m)
        {
            return MissingPrice;
        }

        if (publicPrice >= PublicCatalogQueries.MaxPublicPrice)
        {
            return SuspiciousPrice;
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return EmptyName;
        }

        return Visible;
    }
}

/// <summary>
/// Resumen administrativo de la imagen actual de un producto (US-17).
/// <see cref="Url"/> usa la ruta administrativa sin caché para servir miniaturas incluso de productos ocultos;
/// <see cref="PublicUrl"/> solo tiene valor cuando el producto es visible públicamente.
/// </summary>
public sealed record AdminProductImageSummaryDto(
    string Url,
    string? PublicUrl,
    string? AltText,
    int Width,
    int Height,
    long SizeBytes,
    string MimeType,
    DateTime UpdatedAt);

/// <summary>
/// DTO administrativo de producto para el panel de gestión (US-17).
/// Incluye datos internos exclusivos de administración (<c>Code</c>, <c>Description</c>, <c>Stock</c> y estado de visibilidad)
/// que nunca se exponen en endpoints públicos (docs/business-rules.md, sección 7).
/// </summary>
public sealed record AdminProductDto(
    Guid Id,
    string Code,
    string Description,
    string DisplayName,
    PublicCategoryRefDto Category,
    decimal PublicPrice,
    decimal Stock,
    bool IsActive,
    bool IsVisible,
    string VisibilityStatus,
    AdminProductImageSummaryDto? Image,
    DateTime SyncedAt);

/// <summary>
/// Categoría con conteos totales y visibles exclusivos para el panel administrativo (docs/business-rules.md, sección 7).
/// </summary>
public sealed record AdminCategoryDto(
    string Slug,
    string Name,
    int TotalProducts,
    int VisibleProducts);

/// <summary>
/// Métricas generales del inventario y cobertura de imágenes para la cabecera del panel administrativo (US-17).
/// </summary>
public sealed record AdminCatalogSummaryDto(
    int TotalProducts,
    int VisibleProducts,
    int HiddenProducts,
    int OutOfStockVisibleProducts,
    int ProductsWithImage,
    int ProductsWithoutImage,
    DateTime? LastSyncedAt,
    bool IsSyncStale);
