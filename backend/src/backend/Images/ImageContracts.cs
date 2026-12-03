namespace backend.Images;

/// <summary>Imagen de un producto vista desde la administración (US-16).</summary>
public sealed record AdminProductImageDto(
    Guid ProductId,
    string ImageUrl,
    string? AltText,
    int Width,
    int Height,
    long SizeBytes,
    string MimeType,
    DateTime UpdatedAt);

/// <summary>Cuerpo de <c>PATCH /api/admin/products/{productId}/image</c>. Vacío o <c>null</c> quita el texto alternativo.</summary>
public sealed record UpdateProductImageAltRequest(string? AltText);

/// <summary>Arma las URL de las imágenes de productos.</summary>
public static class ProductImageUrls
{
    /// <summary>
    /// URL pública e inmutable: cambia cuando cambia la imagen, porque lleva el SHA-256 de sus bytes.
    /// Por eso se puede guardar en caché un año sin revalidar.
    /// </summary>
    public static string Build(Guid productId, string contentSha256) =>
        $"/api/products/{productId:D}/image/{contentSha256}";

    /// <summary>URL de administración, que sirve la imagen aunque el producto esté oculto. Sin caché.</summary>
    public static string BuildAdminContent(Guid productId) =>
        $"/api/admin/products/{productId:D}/image/content";

    /// <summary>
    /// URL de administración con huella de versión en query string para forzar al navegador a refrescar la miniatura
    /// en cuanto se reemplaza la imagen, funcionando también para productos ocultos.
    /// </summary>
    public static string BuildAdminContent(Guid productId, string contentSha256) =>
        $"/api/admin/products/{productId:D}/image/content?v={contentSha256}";

    /// <summary>Un SHA-256 en hexadecimal en minúsculas, como lo guarda el servidor.</summary>
    public static bool IsValidSha256(string? value) =>
        value is { Length: 64 } && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}

/// <summary>Encabezados de las respuestas que entregan los bytes de una imagen.</summary>
public static class ImageResponseHeaders
{
    public const string PublicImmutableCacheControl = "public, max-age=31536000, immutable";

    public const string PrivateNoStoreCacheControl = "private, no-store";

    public static void Apply(HttpResponse response, string cacheControl)
    {
        response.Headers.CacheControl = cacheControl;

        // El navegador debe respetar el Content-Type (image/webp) y, si alguien abre la URL directamente,
        // el documento no puede ejecutar nada.
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        response.Headers.ContentDisposition = "inline";
    }
}
