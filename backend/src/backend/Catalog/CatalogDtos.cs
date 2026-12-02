namespace backend.Catalog;

/// <summary>Referencia pública de categoría incluida en el detalle/listado de productos.</summary>
public sealed record PublicCategoryRefDto(string Slug, string Name);

/// <summary>
/// DTO público de producto para el catálogo (US-08).
/// Excluye deliberadamente código (CVE_ART), descripción original de Aspel y cantidad en existencia.
/// <c>ImageUrl</c> es la URL inmutable de la imagen (US-16) o <c>null</c>; <c>ImageAlt</c>, su texto alternativo, si lo tiene.
/// </summary>
public sealed record PublicProductDto(
    Guid Id,
    string Name,
    decimal Price,
    bool Available,
    PublicCategoryRefDto Category,
    string? ImageUrl,
    string? ImageAlt);

/// <summary>
/// DTO público de categoría. No incluye cuántos productos tiene: es información del negocio que el cliente no necesita
/// (docs/business-rules.md, sección 7).
/// </summary>
public sealed record PublicCategoryDto(
    string Slug,
    string Name);

/// <summary>Respuesta paginada estándar de listados (docs/architecture.md).</summary>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>
/// Estado público de actualidad de las existencias del catálogo (US-12).
/// Refleja exclusivamente la última sincronización exitosa (<c>status = 'succeeded'</c>),
/// ignorando intentos fallidos o en ejecución.
/// </summary>
public sealed record PublicCatalogStatusDto(
    DateTime? LastSyncedAt,
    bool IsStale,
    int StaleAfterMinutes);
