using System.Security.Cryptography;
using backend.Images;
using SkiaSharp;

namespace backend.Tests.Images;

public sealed class ProductImageProcessorTests
{
    public static TheoryData<string> ValidFormats => ["jpeg", "png", "webp"];

    private static byte[] Sample(string format, int width, int height) => format switch
    {
        "jpeg" => TestImages.Jpeg(width, height),
        "png" => TestImages.Png(width, height),
        _ => TestImages.Webp(width, height),
    };

    [Theory]
    [MemberData(nameof(ValidFormats))]
    public void Imagen_valida_se_reduce_a_800_px_y_sale_en_webp(string format)
    {
        var result = ProductImageProcessor.Process(Sample(format, 1600, 1200));

        Assert.True(TestImages.IsWebp(result.Content));
        Assert.Equal("image/webp", result.MimeType);
        Assert.Equal(800, result.Width);
        Assert.Equal(600, result.Height);

        using var decoded = SKBitmap.Decode(result.Content);
        Assert.Equal(800, decoded.Width);
        Assert.Equal(600, decoded.Height);
    }

    [Fact]
    public void Imagen_vertical_reduce_el_lado_mayor_y_conserva_la_proporcion()
    {
        var result = ProductImageProcessor.Process(TestImages.Jpeg(1000, 2000));

        Assert.Equal(400, result.Width);
        Assert.Equal(800, result.Height);
    }

    [Fact]
    public void Imagen_pequena_no_se_agranda()
    {
        var result = ProductImageProcessor.Process(TestImages.Png(300, 200));

        Assert.Equal(300, result.Width);
        Assert.Equal(200, result.Height);
    }

    [Fact]
    public void Png_con_transparencia_la_conserva()
    {
        var result = ProductImageProcessor.Process(TestImages.PngWithTransparency(200, 100));

        using var decoded = SKBitmap.Decode(result.Content);
        Assert.True(decoded.GetPixel(10, 50).Alpha < 10, "La mitad transparente debe seguir transparente.");
        Assert.True(decoded.GetPixel(190, 50).Alpha > 245, "La mitad opaca debe seguir opaca.");
    }

    [Fact]
    public void Jpeg_con_exif_y_gps_sale_sin_metadatos()
    {
        var input = TestImages.JpegWithExif(orientation: 1);

        // La prueba solo vale si la entrada de verdad trae el EXIF y SkiaSharp lo reconoce.
        Assert.True(TestImages.Contains(input, "Exif"));
        Assert.True(TestImages.Contains(input, TestImages.GpsMarker));

        var result = ProductImageProcessor.Process(input);

        Assert.False(TestImages.Contains(result.Content, "Exif"));
        Assert.False(TestImages.Contains(result.Content, "EXIF"));
        Assert.False(TestImages.Contains(result.Content, TestImages.GpsMarker));
    }

    [Fact]
    public void Orientacion_exif_se_aplica_antes_de_quitar_los_metadatos()
    {
        // 200×100, rojo a la izquierda y azul a la derecha. Orientación 6: girar 90° en el sentido del reloj.
        var input = TestImages.JpegWithExif(orientation: 6, width: 200, height: 100);
        using (var codec = SKCodec.Create(new MemoryStream(input)))
        {
            Assert.Equal(SKEncodedOrigin.RightTop, codec.EncodedOrigin);
        }

        var result = ProductImageProcessor.Process(input);

        Assert.Equal(100, result.Width);
        Assert.Equal(200, result.Height);

        // Al girar 90° a la derecha, la mitad izquierda (roja) queda arriba y la derecha (azul), abajo.
        using var decoded = SKBitmap.Decode(result.Content);
        var top = decoded.GetPixel(50, 20);
        var bottom = decoded.GetPixel(50, 180);
        Assert.True(top.Red > 200 && top.Blue < 60, $"Arriba debería ser rojo y es {top}.");
        Assert.True(bottom.Blue > 200 && bottom.Red < 60, $"Abajo debería ser azul y es {bottom}.");
    }

    [Fact]
    public void El_hash_es_el_sha256_de_los_bytes_y_es_determinista()
    {
        var input = TestImages.Png(500, 400);

        var first = ProductImageProcessor.Process(input);
        var second = ProductImageProcessor.Process(input);

        Assert.Equal(first.Sha256, second.Sha256);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(first.Content)), first.Sha256);
        Assert.Equal(64, first.Sha256.Length);
    }

    [Fact]
    public void Rechaza_svg()
    {
        AssertRejected(TestImages.Svg(), ProductImageProblemTypes.UnsupportedFormat);
    }

    [Fact]
    public void Rechaza_un_texto_renombrado()
    {
        AssertRejected(TestImages.Text(), ProductImageProblemTypes.UnsupportedFormat);
    }

    [Fact]
    public void Rechaza_gif_aunque_sea_una_imagen_valida()
    {
        AssertRejected(TestImages.Gif(), ProductImageProblemTypes.UnsupportedFormat);
    }

    [Theory]
    [InlineData("jpeg")]
    [InlineData("png")]
    public void Rechaza_una_imagen_cortada(string format)
    {
        AssertRejected(TestImages.Truncate(Sample(format, 600, 400)), ProductImageProblemTypes.Corrupt);
    }

    [Fact]
    public void Rechaza_un_webp_cortado()
    {
        // libwebp no abre un WebP incompleto, así que puede rechazarse como formato no válido o como dañado.
        var ex = Assert.Throws<InvalidProductImageException>(
            () => ProductImageProcessor.Process(TestImages.Truncate(TestImages.Webp(600, 400))));
        Assert.Contains(ex.ProblemType, new[] { ProductImageProblemTypes.Corrupt, ProductImageProblemTypes.UnsupportedFormat });
    }

    [Fact]
    public void Rechaza_demasiados_pixeles_leyendo_solo_el_encabezado()
    {
        // 20000×20000 decodificada ocuparía 1,6 GB; el archivo pesa unos bytes.
        var bomb = TestImages.PngHeaderOnly(20_000, 20_000);
        Assert.True(bomb.Length < 200);

        AssertRejected(bomb, ProductImageProblemTypes.TooManyPixels);
    }

    [Fact]
    public void Rechaza_un_lado_mayor_que_el_maximo_aunque_el_area_sea_pequena()
    {
        AssertRejected(TestImages.PngHeaderOnly(ProductImageProcessor.MaxInputSide + 1, 100), ProductImageProblemTypes.TooManyPixels);
    }

    [Fact]
    public void Rechaza_una_imagen_demasiado_pequena()
    {
        AssertRejected(TestImages.Png(32, 32), ProductImageProblemTypes.TooSmall);
    }

    [Fact]
    public void Rechaza_un_archivo_vacio_o_demasiado_grande()
    {
        AssertRejected([], ProductImageProblemTypes.Corrupt);
        AssertRejected(new byte[ProductImageProcessor.MaxUploadBytes + 1], ProductImageProblemTypes.TooLarge);
    }

    [Fact]
    public void Reduce_un_banner_hasta_el_maximo_de_1600_px_conservando_proporcion()
    {
        var result = ProductImageProcessor.Process(
            TestImages.Jpeg(2400, 900),
            ProductImageProcessor.BannerOutputMaxSide);

        Assert.Equal(1600, result.Width);
        Assert.Equal(600, result.Height);
        Assert.True(TestImages.IsWebp(result.Content));
    }

    private static void AssertRejected(byte[] input, string problemType)
    {
        var ex = Assert.Throws<InvalidProductImageException>(() => ProductImageProcessor.Process(input));
        Assert.Equal(problemType, ex.ProblemType);
    }
}
