namespace backend.Data.Entities;

/// <summary>
/// Bytes de la imagen de un producto (WebP ya procesado). Tabla aparte de <see cref="ProductImage"/> para que los
/// metadatos se lean y actualicen sin traer la imagen. Se borra en cascada con su <see cref="ProductImage"/>.
/// </summary>
public class ProductImageContent
{
    public Guid ProductImageId { get; set; }

    public byte[] Content { get; set; } = [];
}
