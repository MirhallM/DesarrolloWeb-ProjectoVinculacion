using backend.Data.Entities;

namespace backend.Content;

/// <summary>
/// Reglas de validación y publicación de contenido promocional y banners (<c>site_content</c>, US-18).
/// </summary>
public static class SiteContentRules
{
    public const int MaxTitleLength = 200;
    public const int MaxBodyLength = 1000;
    public const int MaxCtaTextLength = 80;

    public static bool TryNormalizeContentType(string? raw, out string contentType, out string? error)
    {
        error = null;
        var normalized = raw?.Trim().ToLowerInvariant();
        if (normalized is SiteContentTypes.Banner or SiteContentTypes.Promotion)
        {
            contentType = normalized;
            return true;
        }

        contentType = string.Empty;
        error = $"El tipo de contenido solo admite '{SiteContentTypes.Banner}' o '{SiteContentTypes.Promotion}'.";
        return false;
    }

    public static bool TryValidateFields(
        string? rawTitle,
        string? rawBody,
        string? rawCtaText,
        int displayOrder,
        DateTime? startAt,
        DateTime? endAt,
        out string title,
        out string? body,
        out string? ctaText,
        out DateTime? normalizedStartAt,
        out DateTime? normalizedEndAt,
        out Dictionary<string, string[]> errors)
    {
        errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        title = (rawTitle ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            errors["title"] = ["El título es obligatorio."];
        }
        else if (title.Length > MaxTitleLength)
        {
            errors["title"] = [$"El título admite como máximo {MaxTitleLength} caracteres."];
        }

        var trimmedBody = rawBody?.Trim();
        body = string.IsNullOrEmpty(trimmedBody) ? null : trimmedBody;
        if (body is { Length: > MaxBodyLength })
        {
            errors["body"] = [$"El texto de apoyo admite como máximo {MaxBodyLength} caracteres."];
        }

        var trimmedCta = rawCtaText?.Trim();
        ctaText = string.IsNullOrEmpty(trimmedCta) ? null : trimmedCta;
        if (ctaText is { Length: > MaxCtaTextLength })
        {
            errors["ctaText"] = [$"El texto del botón admite como máximo {MaxCtaTextLength} caracteres."];
        }

        if (displayOrder < 1)
        {
            errors["displayOrder"] = ["El orden de visualización debe ser mayor o igual a 1."];
        }

        normalizedStartAt = startAt.HasValue ? EnsureUtc(startAt.Value) : null;
        normalizedEndAt = endAt.HasValue ? EnsureUtc(endAt.Value) : null;

        if (normalizedStartAt.HasValue && normalizedEndAt.HasValue && normalizedEndAt.Value <= normalizedStartAt.Value)
        {
            errors["endAt"] = ["La fecha de fin debe ser posterior a la fecha de inicio."];
        }

        return errors.Count == 0;
    }

    /// <summary>
    /// Determina si el elemento está activo y dentro de su ventana de publicación en <paramref name="nowUtc"/>.
    /// </summary>
    public static bool IsCurrentlyPublished(bool isActive, DateTime? startAt, DateTime? endAt, DateTime nowUtc)
    {
        if (!isActive)
        {
            return false;
        }

        var now = EnsureUtc(nowUtc);
        if (startAt.HasValue && EnsureUtc(startAt.Value) > now)
        {
            return false;
        }

        if (endAt.HasValue && EnsureUtc(endAt.Value) <= now)
        {
            return false;
        }

        return true;
    }

    public static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
