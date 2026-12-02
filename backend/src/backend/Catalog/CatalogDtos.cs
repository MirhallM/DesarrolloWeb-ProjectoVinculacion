namespace backend.Catalog;

/// <summary>Referencia pública de categoría incluida en el detalle/listado de productos.</summary>
public sealed record PublicCategoryRefDto(string Slug, string Name);

/// <summary>
/// DTO público de producto para el catálogo (US-08).
/// Excluye deliberadamente código (CVE_ART), descripción original de Aspel y cantidad en existencia.
/// </summary>
public sealed record PublicProductDto(
    Guid Id,
    string Name,
    decimal Price,
    bool Available,
    PublicCategoryRefDto Category,
    string? ImageUrl);

/// <summary>DTO público de categoría con el conteo de productos visibles.</summary>
public sealed record PublicCategoryDto(
    string Slug,
    string Name,
    int ProductCount);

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
