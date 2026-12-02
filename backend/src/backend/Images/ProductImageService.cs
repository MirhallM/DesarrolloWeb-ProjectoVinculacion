using backend.Catalog;
using backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace backend.Images;

public sealed record UpsertProductImageResult(bool ProductFound, bool Created, AdminProductImageDto? Image);

/// <summary>Bytes de una imagen y su versión (SHA-256), para servirlos.</summary>
public sealed record ProductImageBytes(byte[] Content, string MimeType, string ContentSha256);

/// <summary>
/// Guarda, reemplaza, quita y lee las imágenes de productos (US-16). Los bytes viven en PostgreSQL
/// (product_image_contents) y los metadatos en product_images, siempre en la misma transacción.
/// </summary>
public sealed class ProductImageService(AppDbContext db)
{
    public const int MaxAltTextLength = 255;

    public Task<bool> ProductExistsAsync(Guid productId, CancellationToken ct = default) =>
        db.Products.AsNoTracking().AnyAsync(p => p.Id == productId, ct);

    public async Task<AdminProductImageDto?> GetAsync(Guid productId, CancellationToken ct = default)
    {
        var row = await db.ProductImages
            .AsNoTracking()
            .Where(i => i.ProductId == productId)
            .Select(i => new { i.ContentSha256, i.AltText, i.Width, i.Height, i.FileSizeBytes, i.MimeType, i.UpdatedAt })
            .SingleOrDefaultAsync(ct);

        return row is null
            ? null
            : new AdminProductImageDto(
                productId,
                ProductImageUrls.Build(productId, row.ContentSha256),
                row.AltText,
                row.Width,
                row.Height,
                row.FileSizeBytes,
                row.MimeType,
                DateTime.SpecifyKind(row.UpdatedAt, DateTimeKind.Utc));
    }

    /// <summary>
    /// Crea o reemplaza la imagen del producto. Metadatos y bytes se escriben en una transacción: si algo falla, el
    /// producto conserva la imagen anterior (o sigue sin imagen). Dos subidas simultáneas no chocan: gana la última.
    /// </summary>
    /// <param name="altTextProvided">Si es <c>false</c>, al reemplazar se conserva el texto alternativo anterior.</param>
    public async Task<UpsertProductImageResult> UpsertAsync(
        Guid productId,
        ProcessedImage image,
        string? altText,
        bool altTextProvided,
        Guid? uploadedBy,
        CancellationToken ct = default)
    {
        if (!await ProductExistsAsync(productId, ct))
        {
            return new UpsertProductImageResult(ProductFound: false, Created: false, Image: null);
        }

        var strategy = db.Database.CreateExecutionStrategy();
        var created = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            var npgsqlTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();

            Guid imageId;
            bool inserted;
            await using (var upsert = new NpgsqlCommand(
                """
                INSERT INTO product_images
                    (id, product_id, alt_text, mime_type, file_size_bytes, content_sha256, width, height, uploaded_by, created_at, updated_at)
                VALUES (@id, @product_id, @alt_text, @mime_type, @file_size_bytes, @content_sha256, @width, @height, @uploaded_by, now(), now())
                ON CONFLICT (product_id) DO UPDATE SET
                    alt_text = CASE WHEN @alt_text_provided THEN EXCLUDED.alt_text ELSE product_images.alt_text END,
                    mime_type = EXCLUDED.mime_type,
                    file_size_bytes = EXCLUDED.file_size_bytes,
                    content_sha256 = EXCLUDED.content_sha256,
                    width = EXCLUDED.width,
                    height = EXCLUDED.height,
                    uploaded_by = EXCLUDED.uploaded_by,
                    updated_at = now()
                RETURNING id, (xmax = 0) AS inserted
                """,
                connection,
                npgsqlTransaction))
            {
                upsert.Parameters.AddWithValue("id", Guid.NewGuid());
                upsert.Parameters.AddWithValue("product_id", productId);
                upsert.Parameters.Add(new NpgsqlParameter("alt_text", NpgsqlDbType.Varchar) { Value = (object?)altText ?? DBNull.Value });
                upsert.Parameters.AddWithValue("alt_text_provided", altTextProvided);
                upsert.Parameters.AddWithValue("mime_type", image.MimeType);
                upsert.Parameters.AddWithValue("file_size_bytes", (long)image.Content.Length);
                upsert.Parameters.AddWithValue("content_sha256", image.Sha256);
                upsert.Parameters.AddWithValue("width", image.Width);
                upsert.Parameters.AddWithValue("height", image.Height);
                upsert.Parameters.Add(new NpgsqlParameter("uploaded_by", NpgsqlDbType.Uuid) { Value = (object?)uploadedBy ?? DBNull.Value });

                await using var reader = await upsert.ExecuteReaderAsync(ct);
                await reader.ReadAsync(ct);
                imageId = reader.GetGuid(0);
                inserted = reader.GetBoolean(1);
            }

            await using (var content = new NpgsqlCommand(
                """
                INSERT INTO product_image_contents (product_image_id, content)
                VALUES (@product_image_id, @content)
                ON CONFLICT (product_image_id) DO UPDATE SET content = EXCLUDED.content
                """,
                connection,
                npgsqlTransaction))
            {
                content.Parameters.AddWithValue("product_image_id", imageId);
                content.Parameters.Add(new NpgsqlParameter("content", NpgsqlDbType.Bytea) { Value = image.Content });
                await content.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
            return inserted;
        });

        return new UpsertProductImageResult(ProductFound: true, created, await GetAsync(productId, ct));
    }

    /// <summary>Cambia el texto alternativo. Devuelve <c>null</c> si el producto no tiene imagen.</summary>
    public async Task<AdminProductImageDto?> UpdateAltTextAsync(Guid productId, string? altText, CancellationToken ct = default)
    {
        var updated = await db.ProductImages
            .Where(i => i.ProductId == productId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(i => i.AltText, altText).SetProperty(i => i.UpdatedAt, DateTime.UtcNow),
                ct);

        return updated == 0 ? null : await GetAsync(productId, ct);
    }

    /// <summary>Quita la imagen (los bytes se borran en cascada). Idempotente.</summary>
    public Task<int> DeleteAsync(Guid productId, CancellationToken ct = default) =>
        db.ProductImages.Where(i => i.ProductId == productId).ExecuteDeleteAsync(ct);

    /// <summary>
    /// Para la URL pública: <c>true</c> si el producto es visible y su imagen actual tiene esa versión.
    /// No lee los bytes, así que también sirve para responder 304.
    /// </summary>
    public Task<bool> IsPublicImageCurrentAsync(Guid productId, string contentSha256, CancellationToken ct = default) =>
        (from img in db.ProductImages.AsNoTracking()
         join product in db.Products.AsNoTracking().WhereVisible() on img.ProductId equals product.Id
         where img.ProductId == productId && img.ContentSha256 == contentSha256
         select img.Id)
        .AnyAsync(ct);

    /// <summary>Bytes de la imagen actual del producto, esté visible o no. <c>null</c> si no tiene imagen.</summary>
    public Task<ProductImageBytes?> GetContentAsync(Guid productId, CancellationToken ct = default) =>
        (from img in db.ProductImages.AsNoTracking()
         join content in db.ProductImageContents.AsNoTracking() on img.Id equals content.ProductImageId
         where img.ProductId == productId
         select new ProductImageBytes(content.Content, img.MimeType, img.ContentSha256))
        .SingleOrDefaultAsync(ct);

    /// <summary>Recorta el texto alternativo; vacío es <c>null</c>. Devuelve <c>false</c> si es demasiado largo.</summary>
    public static bool TryNormalizeAltText(string? raw, out string? altText)
    {
        altText = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
        return altText is null || altText.Length <= MaxAltTextLength;
    }
}
