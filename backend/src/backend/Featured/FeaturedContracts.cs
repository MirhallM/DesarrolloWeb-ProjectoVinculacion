using backend.Catalog;

namespace backend.Featured;

/// <summary>Producto destacado público ordenado por posición (US-18).</summary>
public sealed record PublicFeaturedProductDto(
    int Position,
    PublicProductDto Product);

/// <summary>Producto destacado visto desde administración, con datos internos y estado de activación.</summary>
public sealed record AdminFeaturedProductDto(
    Guid ProductId,
    string Code,
    string DisplayName,
    string Description,
    PublicCategoryRefDto Category,
    decimal PublicPrice,
    decimal Stock,
    bool IsVisible,
    string? ImageUrl,
    int Position,
    bool IsActive,
    DateTime UpdatedAt);

public sealed record AddFeaturedProductRequest(int? Position = null, bool IsActive = true);

public sealed record UpdateFeaturedProductRequest(bool? IsActive = null, int? Position = null);

public sealed record ReorderFeaturedProductsRequest(IReadOnlyList<Guid> ProductIds);
