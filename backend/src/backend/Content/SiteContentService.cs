using backend.Data;
using backend.Data.Entities;
using backend.Images;
using Microsoft.EntityFrameworkCore;

namespace backend.Content;

/// <summary>
/// Gestión y consulta pública/administrativa de banners y promociones (<c>site_content</c>, US-18).
/// </summary>
public sealed class SiteContentService(AppDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<PublicSiteContentDto>> ListPublicAsync(
        string? contentType = null,
        CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        var query = db.SiteContent
            .AsNoTracking()
            .Where(c =>
                c.IsActive
                && (c.StartAt == null || c.StartAt <= now)
                && (c.EndAt == null || c.EndAt > now));

        if (!string.IsNullOrWhiteSpace(contentType))
        {
            query = query.Where(c => c.ContentType == contentType);
        }

        var rows = await query
            .OrderBy(c => c.DisplayOrder)
            .ThenByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.Id,
                c.ContentType,
                c.Title,
                c.Body,
                c.CtaText,
                c.ContentSha256,
                c.ImagePath,
                c.DisplayOrder,
                c.StartAt,
                c.EndAt,
            })
            .ToListAsync(ct);

        return rows.Select(c => new PublicSiteContentDto(
            c.Id,
            c.ContentType,
            c.Title,
            c.Body,
            c.CtaText,
            c.ContentSha256 is not null
                ? SiteContentUrls.BuildPublicImage(c.Id, c.ContentSha256)
                : (string.IsNullOrWhiteSpace(c.ImagePath) ? null : c.ImagePath),
            c.DisplayOrder,
            c.StartAt.HasValue ? SiteContentRules.EnsureUtc(c.StartAt.Value) : null,
            c.EndAt.HasValue ? SiteContentRules.EnsureUtc(c.EndAt.Value) : null)).ToList();
    }

    public async Task<IReadOnlyList<AdminSiteContentDto>> ListAdminAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        var rows = await db.SiteContent
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .ThenByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(c => ToAdminDto(c, now)).ToList();
    }

    public async Task<AdminSiteContentDto?> GetAdminAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.SiteContent
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == id, ct);

        return row is null ? null : ToAdminDto(row, clock.GetUtcNow().UtcDateTime);
    }

    public async Task<AdminSiteContentDto> CreateAsync(
        string contentType,
        string title,
        string? body,
        string? ctaText,
        bool isActive,
        int displayOrder,
        DateTime? startAt,
        DateTime? endAt,
        ProcessedImage? image,
        Guid? updatedBy,
        CancellationToken ct = default)
    {
        var entity = new SiteContent
        {
            Id = Guid.NewGuid(),
            ContentType = contentType,
            Title = title,
            Body = body,
            CtaText = ctaText,
            DisplayOrder = displayOrder,
            ImagePath = string.Empty,
            ContentSha256 = image?.Sha256,
            Width = image?.Width,
            Height = image?.Height,
            FileSizeBytes = image?.Content.LongLength,
            MimeType = image?.MimeType,
            IsActive = isActive,
            StartAt = startAt,
            EndAt = endAt,
            UpdatedBy = updatedBy,
        };

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        db.SiteContent.Add(entity);
        if (image is not null)
        {
            db.SiteContentImageContents.Add(new SiteContentImageContent
            {
                SiteContentId = entity.Id,
                Content = image.Content,
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return ToAdminDto(entity, clock.GetUtcNow().UtcDateTime);
    }

    public async Task<AdminSiteContentDto?> UpdateMetadataAsync(
        Guid id,
        string contentType,
        string title,
        string? body,
        string? ctaText,
        bool isActive,
        int displayOrder,
        DateTime? startAt,
        DateTime? endAt,
        Guid? updatedBy,
        CancellationToken ct = default)
    {
        var entity = await db.SiteContent.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null)
        {
            return null;
        }

        entity.ContentType = contentType;
        entity.Title = title;
        entity.Body = body;
        entity.CtaText = ctaText;
        entity.IsActive = isActive;
        entity.DisplayOrder = displayOrder;
        entity.StartAt = startAt;
        entity.EndAt = endAt;
        entity.UpdatedBy = updatedBy;

        await db.SaveChangesAsync(ct);
        return ToAdminDto(entity, clock.GetUtcNow().UtcDateTime);
    }

    public async Task<AdminSiteContentDto?> ReplaceImageAsync(
        Guid id,
        ProcessedImage image,
        Guid? updatedBy,
        CancellationToken ct = default)
    {
        var entity = await db.SiteContent.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null)
        {
            return null;
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        entity.ImagePath = string.Empty;
        entity.ContentSha256 = image.Sha256;
        entity.Width = image.Width;
        entity.Height = image.Height;
        entity.FileSizeBytes = image.Content.LongLength;
        entity.MimeType = image.MimeType;
        entity.UpdatedBy = updatedBy;

        var existingBytes = await db.SiteContentImageContents.SingleOrDefaultAsync(b => b.SiteContentId == id, ct);
        if (existingBytes is null)
        {
            db.SiteContentImageContents.Add(new SiteContentImageContent
            {
                SiteContentId = id,
                Content = image.Content,
            });
        }
        else
        {
            existingBytes.Content = image.Content;
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return ToAdminDto(entity, clock.GetUtcNow().UtcDateTime);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var deleted = await db.SiteContent
            .Where(c => c.Id == id)
            .ExecuteDeleteAsync(ct);
        return deleted > 0;
    }

    public Task<bool> IsPublicImageCurrentAsync(Guid id, string sha256, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.SiteContent
            .AsNoTracking()
            .AnyAsync(c =>
                c.Id == id
                && c.ContentSha256 == sha256
                && c.IsActive
                && (c.StartAt == null || c.StartAt <= now)
                && (c.EndAt == null || c.EndAt > now), ct);
    }

    public async Task<ProductImageBytes?> GetImageBytesAsync(Guid id, CancellationToken ct = default)
    {
        var row = await (
            from c in db.SiteContent.AsNoTracking()
            join b in db.SiteContentImageContents.AsNoTracking() on c.Id equals b.SiteContentId
            where c.Id == id && c.ContentSha256 != null && c.MimeType != null
            select new { b.Content, c.MimeType, c.ContentSha256 })
            .SingleOrDefaultAsync(ct);

        return row is null ? null : new ProductImageBytes(row.Content, row.MimeType!, row.ContentSha256!);
    }

    private static AdminSiteContentDto ToAdminDto(SiteContent c, DateTime nowUtc)
    {
        var isPublished = SiteContentRules.IsCurrentlyPublished(c.IsActive, c.StartAt, c.EndAt, nowUtc);
        var adminUrl = c.ContentSha256 is not null
            ? SiteContentUrls.BuildAdminImage(c.Id, c.ContentSha256)
            : (string.IsNullOrWhiteSpace(c.ImagePath) ? null : c.ImagePath);
        var publicUrl = isPublished && c.ContentSha256 is not null
            ? SiteContentUrls.BuildPublicImage(c.Id, c.ContentSha256)
            : (isPublished && !string.IsNullOrWhiteSpace(c.ImagePath) ? c.ImagePath : null);

        return new AdminSiteContentDto(
            c.Id,
            c.ContentType,
            c.Title,
            c.Body,
            c.CtaText,
            adminUrl,
            publicUrl,
            c.Width,
            c.Height,
            c.FileSizeBytes,
            c.IsActive,
            isPublished,
            c.DisplayOrder,
            c.StartAt.HasValue ? SiteContentRules.EnsureUtc(c.StartAt.Value) : null,
            c.EndAt.HasValue ? SiteContentRules.EnsureUtc(c.EndAt.Value) : null,
            SiteContentRules.EnsureUtc(c.CreatedAt),
            SiteContentRules.EnsureUtc(c.UpdatedAt));
    }
}
