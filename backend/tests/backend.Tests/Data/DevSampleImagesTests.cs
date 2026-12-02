using backend.Data.Seed;
using backend.Images;
using SkiaSharp;

namespace backend.Tests.Data;

/// <summary>
/// Las imágenes de prueba de <c>seed-dev</c> se dibujan sin texto: deben generarse también en Linux (CI de Ubuntu y
/// Railway), donde SkiaSharp.NativeAssets.Linux.NoDependencies no trae fuentes.
/// </summary>
public sealed class DevSampleImagesTests
{
    [Fact]
    public void Genera_un_png_valido_que_acepta_el_procesador()
    {
        var png = DevSampleImages.Create("lacteos", "DEV-001");

        using (var codec = SKCodec.Create(new MemoryStream(png)))
        {
            Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
            Assert.Equal(DevSampleImages.Width, codec.Info.Width);
            Assert.Equal(DevSampleImages.Height, codec.Info.Height);
        }

        var processed = ProductImageProcessor.Process(png);
        Assert.Equal(ProductImageProcessor.OutputMaxSide, processed.Width);
    }

    [Fact]
    public void Es_determinista_y_el_color_depende_de_la_categoria()
    {
        Assert.Equal(DevSampleImages.Create("lacteos", "DEV-001"), DevSampleImages.Create("lacteos", "DEV-001"));

        using var lacteos = SKBitmap.Decode(DevSampleImages.Create("lacteos", "DEV-001"));
        using var bebidas = SKBitmap.Decode(DevSampleImages.Create("bebidas", "DEV-001"));
        Assert.NotEqual(lacteos.GetPixel(5, 5), bebidas.GetPixel(5, 5));

        // La forma ocupa el centro, con otro tono que el fondo.
        Assert.NotEqual(lacteos.GetPixel(5, 5), lacteos.GetPixel(DevSampleImages.Width / 2, DevSampleImages.Height / 2));
    }
}
