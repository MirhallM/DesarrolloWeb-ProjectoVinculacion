using System.Security.Cryptography;
using SkiaSharp;

namespace backend.Images;

/// <summary>Imagen ya procesada, lista para guardar: WebP sin metadatos.</summary>
public sealed record ProcessedImage(byte[] Content, int Width, int Height, string Sha256)
{
    public string MimeType => ProductImageProcessor.OutputMimeType;
}

/// <summary>La imagen recibida no se acepta. <see cref="ProblemType"/> es uno de <see cref="ProductImageProblemTypes"/>.</summary>
public sealed class InvalidProductImageException(string problemType, string detail) : Exception(detail)
{
    public string ProblemType { get; } = problemType;
}

/// <summary>
/// Valida y normaliza las imágenes de productos (US-16) con SkiaSharp (MIT):
/// <list type="number">
/// <item>Reconoce el formato por el contenido (nunca por la extensión ni el Content-Type): solo JPEG, PNG y WebP.</item>
/// <item>Revisa las dimensiones en el encabezado, antes de decodificar (imágenes diseñadas para agotar la memoria).</item>
/// <item>Decodifica la imagen completa: un archivo cortado o dañado se rechaza.</item>
/// <item>Reduce el lado mayor a <see cref="OutputMaxSide"/> px (nunca agranda) y aplica la orientación EXIF.</item>
/// <item>Vuelve a codificar siempre a WebP: se pierden EXIF, GPS y cualquier otro dato del archivo original.</item>
/// </list>
/// </summary>
public sealed class ProductImageProcessor
{
    /// <summary>Tamaño máximo del archivo recibido. Muy por debajo de los 10 MB del reenvío de Next.js (docs/deployment.md).</summary>
    public const long MaxUploadBytes = 5 * 1024 * 1024;

    /// <summary>Lado máximo aceptado, en píxeles.</summary>
    public const int MaxInputSide = 8000;

    /// <summary>Área máxima aceptada: 25 MP son unos 100 MB decodificados.</summary>
    public const long MaxInputPixels = 25_000_000;

    /// <summary>Lado mínimo aceptado, en píxeles.</summary>
    public const int MinInputSide = 64;

    /// <summary>Lado mayor de la imagen guardada para productos.</summary>
    public const int OutputMaxSide = 800;

    /// <summary>Lado mayor de la imagen guardada para banners promocionales (US-18).</summary>
    public const int BannerOutputMaxSide = 1600;

    public const int WebpQuality = 80;

    public const string OutputMimeType = "image/webp";

    // Limita cuántas imágenes se decodifican a la vez: cada una puede ocupar ~100 MB mientras se procesa.
    private readonly SemaphoreSlim _gate = new(2, 2);

    public Task<ProcessedImage> ProcessAsync(byte[] input, CancellationToken ct = default) =>
        ProcessAsync(input, OutputMaxSide, ct);

    public async Task<ProcessedImage> ProcessAsync(byte[] input, int outputMaxSide, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return Process(input, outputMaxSide);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Procesa la imagen. Lanza <see cref="InvalidProductImageException"/> si no se acepta.</summary>
    public static ProcessedImage Process(byte[] input, int outputMaxSide = OutputMaxSide)
    {
        if (input.Length == 0)
        {
            throw new InvalidProductImageException(ProductImageProblemTypes.Corrupt, "El archivo está vacío.");
        }

        if (input.Length > MaxUploadBytes)
        {
            throw new InvalidProductImageException(
                ProductImageProblemTypes.TooLarge,
                $"La imagen pesa más de {MaxUploadBytes / (1024 * 1024)} MB.");
        }

        using var data = SKData.CreateCopy(input);
        using var codec = SKCodec.Create(data)
            ?? throw new InvalidProductImageException(
                ProductImageProblemTypes.UnsupportedFormat,
                "El archivo no es una imagen JPEG, PNG o WebP.");

        if (codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
        {
            throw new InvalidProductImageException(
                ProductImageProblemTypes.UnsupportedFormat,
                "Solo se aceptan imágenes JPEG, PNG o WebP.");
        }

        // Solo el encabezado: todavía no se reservó memoria para los píxeles.
        var width = codec.Info.Width;
        var height = codec.Info.Height;
        if (width > MaxInputSide || height > MaxInputSide || (long)width * height > MaxInputPixels)
        {
            throw new InvalidProductImageException(
                ProductImageProblemTypes.TooManyPixels,
                $"La imagen mide {width}×{height} px. El máximo es {MaxInputSide} px por lado y {MaxInputPixels / 1_000_000} megapíxeles.");
        }

        if (width < MinInputSide || height < MinInputSide)
        {
            throw new InvalidProductImageException(
                ProductImageProblemTypes.TooSmall,
                $"La imagen mide {width}×{height} px. El mínimo es {MinInputSide} px por lado.");
        }

        using var decoded = Decode(codec, outputMaxSide);
        using var resized = Resize(decoded, outputMaxSide);
        using var oriented = ApplyOrigin(resized, codec.EncodedOrigin);

        using var pixmap = oriented.PeekPixels();
        using var encoded = pixmap.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossy, WebpQuality))
            ?? throw new InvalidOperationException("SkiaSharp no pudo codificar la imagen a WebP.");

        var bytes = encoded.ToArray();
        return new ProcessedImage(bytes, oriented.Width, oriented.Height, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    /// <summary>
    /// Decodifica la imagen completa a sRGB. En JPEG usa el escalado nativo del decodificador (1/2, 1/4, 1/8) cuando el
    /// resultado sigue siendo mayor que la salida: lee el archivo entero, pero ocupa mucha menos memoria.
    /// </summary>
    private static SKBitmap Decode(SKCodec codec, int outputMaxSide)
    {
        var size = new SKSizeI(codec.Info.Width, codec.Info.Height);
        if (codec.EncodedFormat == SKEncodedImageFormat.Jpeg)
        {
            var longest = Math.Max(size.Width, size.Height);
            var scaled = codec.GetScaledDimensions(Math.Min(1f, (float)outputMaxSide / longest));
            if (Math.Max(scaled.Width, scaled.Height) >= outputMaxSide)
            {
                size = scaled;
            }
        }

        var alphaType = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, alphaType, SKColorSpace.CreateSrgb());

        var bitmap = new SKBitmap();
        if (!bitmap.TryAllocPixels(info))
        {
            bitmap.Dispose();
            throw new InvalidOperationException("No hay memoria para decodificar la imagen.");
        }

        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result != SKCodecResult.Success)
        {
            bitmap.Dispose();
            throw new InvalidProductImageException(
                ProductImageProblemTypes.Corrupt,
                "La imagen está incompleta o dañada.");
        }

        return bitmap;
    }

    private static SKBitmap Resize(SKBitmap source, int outputMaxSide)
    {
        var longest = Math.Max(source.Width, source.Height);
        if (longest <= outputMaxSide)
        {
            return source.Copy();
        }

        var scale = (double)outputMaxSide / longest;
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));

        // Sin espacio de color: el WebP no lleva perfil ICC. Los píxeles ya están en sRGB (Decode).
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, source.AlphaType);
        return source.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? throw new InvalidOperationException("SkiaSharp no pudo redimensionar la imagen.");
    }

    /// <summary>
    /// Aplica la orientación EXIF (fotos de celular): al volver a codificar se pierde la etiqueta y, sin esto, la imagen
    /// quedaría girada. La matriz lleva cada punto (x, y) de la imagen guardada a su posición en la imagen derecha.
    /// </summary>
    internal static SKBitmap ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
    {
        float w = source.Width, h = source.Height;

        // dstX = ScaleX·x + SkewX·y + TransX;  dstY = SkewY·x + ScaleY·y + TransY
        SKMatrix? matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => null,
        };

        if (matrix is null)
        {
            return source.Copy();
        }

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var info = new SKImageInfo(
            swap ? source.Height : source.Width,
            swap ? source.Width : source.Height,
            source.ColorType,
            source.AlphaType);

        var result = new SKBitmap(info);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);
        canvas.SetMatrix(matrix.Value);
        // Giros de 90° exactos: muestreo por vecino más cercano y copia directa de los píxeles (incluida la transparencia).
        using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
        canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        canvas.Flush();
        return result;
    }
}
