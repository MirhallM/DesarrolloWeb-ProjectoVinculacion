namespace backend.Images;

/// <summary>Valores de <c>ProblemDetails.type</c> de los errores de imágenes de productos (US-16).</summary>
public static class ProductImageProblemTypes
{
    /// <summary>No es JPEG, PNG ni WebP (por ejemplo, SVG, GIF o un texto renombrado). 400.</summary>
    public const string UnsupportedFormat = "image-unsupported-format";

    /// <summary>La imagen está cortada o dañada, o el archivo está vacío. 400.</summary>
    public const string Corrupt = "image-corrupt";

    /// <summary>Demasiados píxeles o un lado demasiado grande. 400.</summary>
    public const string TooManyPixels = "image-too-many-pixels";

    /// <summary>Algún lado mide menos del mínimo. 400.</summary>
    public const string TooSmall = "image-too-small";

    /// <summary>El archivo pesa más del límite. 413.</summary>
    public const string TooLarge = "image-too-large";

    /// <summary>Falta el archivo en el formulario. 400.</summary>
    public const string Missing = "image-missing";
}
