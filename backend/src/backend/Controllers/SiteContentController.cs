using backend.Content;
using backend.Images;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace backend.Controllers;

/// <summary>
/// Endpoints públicos de consulta de banners y promociones vigentes (<c>site_content</c>, US-18).
/// Solo expone contenido activo y dentro de su ventana de publicación.
/// </summary>
[ApiController]
[Route("api/site-content")]
public sealed class SiteContentController(SiteContentService service) : ControllerBase
{
    /// <summary>
    /// Lista los elementos activos y vigentes, opcionalmente filtrados por <c>type</c> (<c>banner</c> o <c>promotion</c>).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PublicSiteContentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetPublished(
        [FromQuery] string? type = null,
        CancellationToken ct = default)
    {
        Response.Headers.CacheControl = "no-store";

        string? normalizedType = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!SiteContentRules.TryNormalizeContentType(type, out var parsedType, out var error))
            {
                ModelState.AddModelError(nameof(type), error!);
                return ValidationProblem(ModelState);
            }

            normalizedType = parsedType;
        }

        var items = await service.ListPublicAsync(normalizedType, ct);
        return Ok(items);
    }

    /// <summary>
    /// Sirve los bytes WebP de un banner o promoción activa y vigente con caché inmutable.
    /// Responde 404 si el contenido está inactivo, fuera de vigencia o la versión ya cambió.
    /// </summary>
    [HttpGet("{id:guid}/image/{version}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetImage(Guid id, string version, CancellationToken ct = default)
    {
        if (!ProductImageUrls.IsValidSha256(version) || !await service.IsPublicImageCurrentAsync(id, version, ct))
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Imagen no encontrada",
                detail: "La imagen no existe o no está publicada actualmente.");
        }

        var etag = new EntityTagHeaderValue($"\"{version}\"");
        ImageResponseHeaders.Apply(Response, ImageResponseHeaders.PublicImmutableCacheControl);
        Response.Headers.ETag = etag.ToString();

        if (Request.GetTypedHeaders().IfNoneMatch.Any(tag => tag.Compare(etag, useStrongComparison: false) || tag.Equals(EntityTagHeaderValue.Any)))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var bytes = await service.GetImageBytesAsync(id, ct);
        if (bytes is null || bytes.ContentSha256 != version)
        {
            Response.Headers.Remove(HeaderNames.ETag);
            Response.Headers.CacheControl = "no-store";
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Imagen no encontrada",
                detail: "La imagen no existe o ya no es la actual.");
        }

        return File(bytes.Content, bytes.MimeType);
    }
}
