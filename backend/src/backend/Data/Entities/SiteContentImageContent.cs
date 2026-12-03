namespace backend.Data.Entities;

/// <summary>
/// Bytes de la imagen de un banner o promoción de <see cref="SiteContent"/> (US-18).
/// Vive en una tabla aparte para no cargar <c>bytea</c> al listar o administrar metadatos.
/// </summary>
public class SiteContentImageContent
{
    public Guid SiteContentId { get; set; }

    public byte[] Content { get; set; } = [];
}
