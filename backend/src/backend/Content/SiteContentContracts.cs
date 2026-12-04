namespace backend.Content;

/// <summary>DTO público de banner o promoción activa y dentro de vigencia (US-18).</summary>
public sealed record PublicSiteContentDto(
    Guid Id,
    string ContentType,
    string Title,
    string? Body,
    string? CtaText,
    string? ImageUrl,
    int DisplayOrder,
    DateTime? StartAt,
    DateTime? EndAt);

/// <summary>DTO administrativo completo de <c>site_content</c> (US-18).</summary>
public sealed record AdminSiteContentDto(
    Guid Id,
    string ContentType,
    string Title,
    string? Body,
    string? CtaText,
    string? ImageUrl,
    string? PublicImageUrl,
    int? Width,
    int? Height,
    long? FileSizeBytes,
    bool IsActive,
    bool IsCurrentlyPublished,
    int DisplayOrder,
    DateTime? StartAt,
    DateTime? EndAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>Solicitud JSON para actualizar metadatos, vigencia o estado de activación de un contenido.</summary>
public sealed record UpdateSiteContentRequest(
    string? ContentType,
    string? Title,
    string? Body,
    string? CtaText,
    bool? IsActive,
    int? DisplayOrder,
    DateTime? StartAt,
    DateTime? EndAt,
    bool ClearStartAt = false,
    bool ClearEndAt = false);

public static class SiteContentUrls
{
    public static string BuildPublicImage(Guid id, string contentSha256) =>
        $"/api/site-content/{id:D}/image/{contentSha256}";

    public static string BuildAdminImage(Guid id, string contentSha256) =>
        $"/api/admin/site-content/{id:D}/image?v={contentSha256}";
}
