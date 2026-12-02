using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using SkiaSharp;

namespace backend.Tests.Images;

/// <summary>
/// Imágenes de prueba generadas en código (sin archivos binarios en el repositorio), compartidas por las pruebas
/// unitarias del procesador y las de integración de la API.
/// </summary>
internal static class TestImages
{
    /// <summary>Texto que va dentro del EXIF (en la etiqueta GPSMapDatum del bloque GPS) de <see cref="JpegWithExif"/>.</summary>
    public const string GpsMarker = "NETTES-GPS-MARK";

    /// <summary>Imagen de dos colores: mitad izquierda <paramref name="left"/>, mitad derecha <paramref name="right"/>.</summary>
    public static byte[] Encode(
        SKEncodedImageFormat format,
        int width,
        int height,
        SKColor? left = null,
        SKColor? right = null,
        int quality = 90)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
            paint.Color = left ?? SKColors.Red;
            canvas.DrawRect(0, 0, width / 2f, height, paint);
            paint.Color = right ?? SKColors.Blue;
            canvas.DrawRect(width / 2f, 0, width - width / 2f, height, paint);
        }

        using var pixmap = bitmap.PeekPixels();
        using var data = pixmap.Encode(format, quality)
            ?? throw new InvalidOperationException($"SkiaSharp no pudo codificar {format}.");
        return data.ToArray();
    }

    public static byte[] Jpeg(int width = 400, int height = 300) => Encode(SKEncodedImageFormat.Jpeg, width, height);

    public static byte[] Png(int width = 400, int height = 300) => Encode(SKEncodedImageFormat.Png, width, height);

    public static byte[] Webp(int width = 400, int height = 300) => Encode(SKEncodedImageFormat.Webp, width, height);

    /// <summary>PNG con la mitad izquierda totalmente transparente.</summary>
    public static byte[] PngWithTransparency(int width = 200, int height = 100) =>
        Encode(SKEncodedImageFormat.Png, width, height, left: SKColors.Transparent, right: SKColors.Green);

    /// <summary>
    /// JPEG con un segmento APP1 de EXIF insertado a mano: la orientación indicada y un bloque GPS con
    /// <see cref="GpsMarker"/>. Así se prueba que la salida no conserva EXIF ni GPS y que se aplica la orientación.
    /// </summary>
    public static byte[] JpegWithExif(ushort orientation, int width = 200, int height = 100)
    {
        var jpeg = Jpeg(width, height);
        var tiff = BuildExifTiff(orientation);

        var app1 = new byte[4 + 6 + tiff.Length];
        app1[0] = 0xFF;
        app1[1] = 0xE1;
        BinaryPrimitives.WriteUInt16BigEndian(app1.AsSpan(2), (ushort)(2 + 6 + tiff.Length));
        Encoding.ASCII.GetBytes("Exif\0\0").CopyTo(app1, 4);
        tiff.CopyTo(app1, 10);

        // Justo después de SOI (FF D8).
        return [.. jpeg.AsSpan(0, 2), .. app1, .. jpeg.AsSpan(2)];
    }

    private static byte[] BuildExifTiff(ushort orientation)
    {
        // TIFF little-endian: encabezado (8) + IFD0 con Orientation y el puntero al bloque GPS (2 + 2·12 + 4 = 30)
        // + IFD de GPS con GPSMapDatum (2 + 12 + 4 = 18) + el texto (16 bytes con el NUL).
        var marker = Encoding.ASCII.GetBytes(GpsMarker + "\0");
        const int ifd0Offset = 8;
        const int gpsIfdOffset = ifd0Offset + 30;
        const int markerOffset = gpsIfdOffset + 18;
        var tiff = new byte[markerOffset + marker.Length];
        var span = tiff.AsSpan();

        "II"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], 42);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], ifd0Offset);

        var p = ifd0Offset;
        BinaryPrimitives.WriteUInt16LittleEndian(span[p..], 2);
        p += 2;
        WriteEntry(span[p..], tag: 0x0112, type: 3, count: 1, value: orientation); // Orientation (SHORT)
        p += 12;
        WriteEntry(span[p..], tag: 0x8825, type: 4, count: 1, value: gpsIfdOffset); // GPSInfo (LONG)
        p += 12;
        BinaryPrimitives.WriteUInt32LittleEndian(span[p..], 0);

        p = gpsIfdOffset;
        BinaryPrimitives.WriteUInt16LittleEndian(span[p..], 1);
        p += 2;
        WriteEntry(span[p..], tag: 0x0012, type: 2, count: (uint)marker.Length, value: markerOffset); // GPSMapDatum (ASCII)
        p += 12;
        BinaryPrimitives.WriteUInt32LittleEndian(span[p..], 0);

        marker.CopyTo(span[markerOffset..]);
        return tiff;
    }

    private static void WriteEntry(Span<byte> span, ushort tag, ushort type, uint count, uint value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(span, tag);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], type);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], value);
    }

    /// <summary>
    /// PNG que declara <paramref name="width"/>×<paramref name="height"/> en IHDR pero casi no trae datos: una imagen
    /// diseñada para agotar la memoria si se decodificara. Debe rechazarse leyendo solo el encabezado.
    /// </summary>
    public static byte[] PngHeaderOnly(int width, int height)
    {
        using var output = new MemoryStream();
        output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; // profundidad
        ihdr[9] = 2; // RGB
        WriteChunk(output, "IHDR", ihdr);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(new byte[16]);
        }

        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);

        var typeAndData = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        output.Write(typeAndData);

        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typeAndData));
        output.Write(crc);
    }

    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    /// <summary>GIF válido de 1×1.</summary>
    public static byte[] Gif() =>
    [
        0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0xFF, 0xFF, 0x21, 0xF9, 0x04, 0x01, 0x00, 0x00, 0x00, 0x00, 0x2C, 0x00, 0x00, 0x00, 0x00,
        0x01, 0x00, 0x01, 0x00, 0x00, 0x02, 0x02, 0x44, 0x01, 0x00, 0x3B,
    ];

    public static byte[] Svg() =>
        """<svg xmlns="http://www.w3.org/2000/svg" width="400" height="300"><script>alert(1)</script><rect width="400" height="300" fill="red"/></svg>"""u8.ToArray();

    public static byte[] Text() => "Esto no es una imagen, aunque el archivo se llame foto.jpg."u8.ToArray();

    public static byte[] Truncate(byte[] bytes) => bytes[..(bytes.Length / 2)];

    public static bool Contains(byte[] haystack, string text) =>
        haystack.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0;

    public static bool IsWebp(byte[] bytes) =>
        bytes.Length > 12 && Contains(bytes[..4], "RIFF") && Contains(bytes[8..12], "WEBP");
}
