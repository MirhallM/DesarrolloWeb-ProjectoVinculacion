using System.Security.Cryptography;
using System.Text;
using SkiaSharp;

namespace backend.Data.Seed;

/// <summary>
/// Imágenes sintéticas para los productos de prueba de <c>seed-dev</c>: un color por categoría y una forma simple
/// elegida por el código. Sin texto a propósito: dibujar texto necesita fuentes (fontconfig y freetype), y el paquete
/// SkiaSharp.NativeAssets.Linux.NoDependencies no las trae ni en el CI de Ubuntu ni en la imagen de Railway.
/// Deterministas: el mismo producto da siempre los mismos bytes, así que repetir la siembra no cambia la URL.
/// </summary>
public static class DevSampleImages
{
    public const int Width = 800;
    public const int Height = 600;

    private enum Shape
    {
        Circle,
        RoundedSquare,
        Triangle,
        Diamond,
    }

    /// <summary>PNG de <see cref="Width"/>×<see cref="Height"/>.</summary>
    public static byte[] Create(string categorySlug, string productCode)
    {
        // string.GetHashCode cambia en cada proceso: se usa SHA-256 para que el resultado sea estable.
        var hue = StableHash(categorySlug) % 360;
        var shape = (Shape)(StableHash(productCode) % 4);

        using var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColor.FromHsl(hue, 45, 88));

            using var paint = new SKPaint { Color = SKColor.FromHsl(hue, 55, 45), IsAntialias = true };
            const float cx = Width / 2f, cy = Height / 2f, r = 170f;
            switch (shape)
            {
                case Shape.Circle:
                    canvas.DrawCircle(cx, cy, r, paint);
                    break;
                case Shape.RoundedSquare:
                    canvas.DrawRoundRect(cx - r, cy - r, 2 * r, 2 * r, 40, 40, paint);
                    break;
                case Shape.Triangle:
                    using (var path = new SKPathBuilder())
                    {
                        path.MoveTo(cx, cy - r);
                        path.LineTo(cx + r, cy + r * 0.8f);
                        path.LineTo(cx - r, cy + r * 0.8f);
                        path.Close();
                        using var triangle = path.Detach();
                        canvas.DrawPath(triangle, paint);
                    }

                    break;
                default:
                    using (var path = new SKPathBuilder())
                    {
                        path.MoveTo(cx, cy - r);
                        path.LineTo(cx + r, cy);
                        path.LineTo(cx, cy + r);
                        path.LineTo(cx - r, cy);
                        path.Close();
                        using var diamond = path.Detach();
                        canvas.DrawPath(diamond, paint);
                    }

                    break;
            }
        }

        using var pixmap = bitmap.PeekPixels();
        using var data = pixmap.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException("SkiaSharp no pudo codificar la imagen de prueba.");
        return data.ToArray();
    }

    private static uint StableHash(string value) =>
        BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(value)), 0);
}
