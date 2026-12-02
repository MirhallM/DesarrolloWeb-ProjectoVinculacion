namespace backend.Data.Entities;

/// <summary>
/// Metadatos de la imagen de un producto (una por producto; reemplazarla actualiza la misma fila).
/// Los bytes viven en <see cref="ProductImageContent"/> (tabla product_image_contents), en PostgreSQL: así EF no los carga
/// al consultar o actualizar los metadatos. Ver docs/architecture.md (decisión de almacenamiento de US-16).
/// </summary>
public class ProductImage : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid ProductId { get; set; }

    public Product Product { get; set; } = null!;

    /// <summary>
    /// Obsoleta desde US-16: siempre vacía. Se conserva solo para que el contenedor anterior siga funcionando durante el
    /// despliegue de la migración (lee esta columna y, vacía, devuelve la imagen genérica). Se quita en una migración posterior.
    /// </summary>
    public string ImagePath { get; set; } = string.Empty;

    public string? AltText { get; set; }

    public string MimeType { get; set; } = string.Empty;

    /// <summary>Tamaño en bytes de la imagen guardada (ya procesada).</summary>
    public long FileSizeBytes { get; set; }

    /// <summary>SHA-256 en hexadecimal (minúsculas) de los bytes guardados. Versión de la URL pública y ETag.</summary>
    public string ContentSha256 { get; set; } = string.Empty;

    public int Width { get; set; }

    public int Height { get; set; }

    public Guid? UploadedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
