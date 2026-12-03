namespace backend.Data.Entities;

/// <summary>
/// Banner o promoción administrado desde el panel.
/// </summary>
public class SiteContent : IHasTimestamps
{
    public Guid Id { get; set; }

    /// <summary>Uno de los valores de <see cref="SiteContentTypes"/>.</summary>
    public string ContentType { get; set; } = SiteContentTypes.Banner;

    public string Title { get; set; } = string.Empty;

    public string? Body { get; set; }

    /// <summary>Texto opcional del botón de acción (p. ej. "Ver ofertas frescas").</summary>
    public string? CtaText { get; set; }

    /// <summary>Orden de aparición en el sitio público (menor primero).</summary>
    public int DisplayOrder { get; set; } = 1;

    /// <summary>Ruta o referencia heredada; vacía cuando la imagen se almacena en <c>site_content_image_contents</c>.</summary>
    public string? ImagePath { get; set; }

    /// <summary>SHA-256 en hexadecimal de la imagen WebP guardada en PostgreSQL (US-18).</summary>
    public string? ContentSha256 { get; set; }

    public int? Width { get; set; }

    public int? Height { get; set; }

    public long? FileSizeBytes { get; set; }

    public string? MimeType { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime? StartAt { get; set; }

    public DateTime? EndAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

public static class SiteContentTypes
{
    public const string Banner = "banner";
    public const string Promotion = "promotion";
}
