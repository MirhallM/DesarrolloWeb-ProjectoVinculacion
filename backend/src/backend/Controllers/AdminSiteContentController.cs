using System.Globalization;
using System.Security.Claims;
using backend.Auth;
using backend.Content;
using backend.Data.Entities;
using backend.Images;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// Administración de banners y contenido promocional (<c>site_content</c>, US-18).
/// Exige rol <c>Admin</c> y privilegio <c>site:content:manage</c>.
/// </summary>
[ApiController]
[Route("api/admin/site-content")]
[RequireAdminPermission(AppPermissions.SiteContentManage)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminSiteContentController(
    SiteContentService service,
    ProductImageProcessor processor,
    ILogger<AdminSiteContentController> logger) : ControllerBase
{
    private const long MultipartOverheadBytes = 64 * 1024;
    private const long MaxRequestBytes = ProductImageProcessor.MaxUploadBytes + MultipartOverheadBytes;

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AdminSiteContentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminSiteContentDto>>> List(CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
        return Ok(await service.ListAdminAsync(ct));
    }

    [HttpGet("{id:guid}/image")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAdminImage(Guid id, CancellationToken ct = default)
    {
        var bytes = await service.GetImageBytesAsync(id, ct);
        if (bytes is null)
        {
            Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
            return NotFoundContent(id);
        }

        ImageResponseHeaders.Apply(Response, ImageResponseHeaders.PrivateNoStoreCacheControl);
        return File(bytes.Content, bytes.MimeType);
    }

    /// <summary>
    /// Crea un banner o promoción mediante <c>multipart/form-data</c>.
    /// Para <c>banner</c>, el campo <c>file</c> es obligatorio; para <c>promotion</c> es opcional.
    /// </summary>
    [HttpPost]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<AdminSiteContentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Create(CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;

        var (form, formError) = await ReadMultipartFormAsync(ct);
        if (formError is not null)
        {
            return formError;
        }

        var rawType = form!.TryGetValue("contentType", out var typeVal) ? typeVal.ToString() : SiteContentTypes.Banner;
        if (!SiteContentRules.TryNormalizeContentType(rawType, out var contentType, out var typeError))
        {
            ModelState.AddModelError("contentType", typeError!);
        }

        var rawTitle = form.TryGetValue("title", out var titleVal) ? titleVal.ToString() : null;
        var rawBody = form.TryGetValue("body", out var bodyVal) ? bodyVal.ToString() : null;
        var rawCta = form.TryGetValue("ctaText", out var ctaVal) ? ctaVal.ToString() : null;

        var isActive = true;
        if (form.TryGetValue("isActive", out var activeVal) && !string.IsNullOrWhiteSpace(activeVal))
        {
            if (!bool.TryParse(activeVal.ToString(), out isActive))
            {
                ModelState.AddModelError("isActive", "El campo 'isActive' debe ser booleano.");
            }
        }

        var displayOrder = 1;
        if (form.TryGetValue("displayOrder", out var orderVal) && !string.IsNullOrWhiteSpace(orderVal))
        {
            if (!int.TryParse(orderVal.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out displayOrder))
            {
                ModelState.AddModelError("displayOrder", "El orden de visualización debe ser un número entero.");
            }
        }

        DateTime? startAt = null;
        if (form.TryGetValue("startAt", out var startVal) && !string.IsNullOrWhiteSpace(startVal))
        {
            if (!DateTimeOffset.TryParse(startVal.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            {
                ModelState.AddModelError("startAt", "La fecha de inicio no tiene un formato válido.");
            }
            else
            {
                startAt = dto.UtcDateTime;
            }
        }

        DateTime? endAt = null;
        if (form.TryGetValue("endAt", out var endVal) && !string.IsNullOrWhiteSpace(endVal))
        {
            if (!DateTimeOffset.TryParse(endVal.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            {
                ModelState.AddModelError("endAt", "La fecha de fin no tiene un formato válido.");
            }
            else
            {
                endAt = dto.UtcDateTime;
            }
        }

        if (!SiteContentRules.TryValidateFields(
                rawTitle,
                rawBody,
                rawCta,
                displayOrder,
                startAt,
                endAt,
                out var title,
                out var body,
                out var ctaText,
                out var normalizedStart,
                out var normalizedEnd,
                out var fieldErrors))
        {
            foreach (var (key, messages) in fieldErrors)
            {
                foreach (var msg in messages)
                {
                    ModelState.AddModelError(key, msg);
                }
            }
        }

        var file = form.Files.GetFile("file");
        if (contentType == SiteContentTypes.Banner && (file is null || file.Length == 0))
        {
            ModelState.AddModelError("file", "Los banners requieren una imagen JPEG, PNG o WebP.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        ProcessedImage? processedImage = null;
        if (file is { Length: > 0 })
        {
            var (img, imgError) = await ProcessUploadedFileAsync(file, ct);
            if (imgError is not null)
            {
                return imgError;
            }

            processedImage = img;
        }

        var created = await service.CreateAsync(
            contentType,
            title,
            body,
            ctaText,
            isActive,
            displayOrder,
            normalizedStart,
            normalizedEnd,
            processedImage,
            CurrentUserId(),
            ct);

        return Created($"/api/admin/site-content/{created.Id}", created);
    }

    /// <summary>
    /// Actualiza título, texto, CTA, estado de activación, orden o fechas de vigencia.
    /// </summary>
    [HttpPatch("{id:guid}")]
    [ProducesResponseType<AdminSiteContentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateMetadata(
        Guid id,
        UpdateSiteContentRequest request,
        CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;

        var existing = await service.GetAdminAsync(id, ct);
        if (existing is null)
        {
            return NotFoundContent(id);
        }

        var contentType = existing.ContentType;
        if (request.ContentType is not null &&
            !SiteContentRules.TryNormalizeContentType(request.ContentType, out contentType, out var typeError))
        {
            ModelState.AddModelError(nameof(request.ContentType), typeError!);
        }

        var effectiveTitle = request.Title ?? existing.Title;
        var effectiveBody = request.Body ?? existing.Body;
        var effectiveCta = request.CtaText ?? existing.CtaText;
        var effectiveActive = request.IsActive ?? existing.IsActive;
        var effectiveOrder = request.DisplayOrder ?? existing.DisplayOrder;
        var effectiveStart = request.ClearStartAt ? null : (request.StartAt ?? existing.StartAt);
        var effectiveEnd = request.ClearEndAt ? null : (request.EndAt ?? existing.EndAt);

        if (!SiteContentRules.TryValidateFields(
                effectiveTitle,
                effectiveBody,
                effectiveCta,
                effectiveOrder,
                effectiveStart,
                effectiveEnd,
                out var title,
                out var body,
                out var ctaText,
                out var normalizedStart,
                out var normalizedEnd,
                out var fieldErrors))
        {
            foreach (var (key, messages) in fieldErrors)
            {
                foreach (var msg in messages)
                {
                    ModelState.AddModelError(key, msg);
                }
            }
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var updated = await service.UpdateMetadataAsync(
            id,
            contentType,
            title,
            body,
            ctaText,
            effectiveActive,
            effectiveOrder,
            normalizedStart,
            normalizedEnd,
            CurrentUserId(),
            ct);

        return updated is null ? NotFoundContent(id) : Ok(updated);
    }

    /// <summary>Reemplaza la imagen de un banner o promoción existente.</summary>
    [HttpPut("{id:guid}/image")]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<AdminSiteContentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> ReplaceImage(Guid id, CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;

        var existing = await service.GetAdminAsync(id, ct);
        if (existing is null)
        {
            return NotFoundContent(id);
        }

        var (form, formError) = await ReadMultipartFormAsync(ct);
        if (formError is not null)
        {
            return formError;
        }

        var file = form!.Files.GetFile("file");
        if (file is null || file.Length == 0)
        {
            return ImageProblem(
                StatusCodes.Status400BadRequest,
                ProductImageProblemTypes.Missing,
                "Falta la imagen",
                "Selecciona una imagen JPEG, PNG o WebP en el campo 'file'.");
        }

        var (processed, imgError) = await ProcessUploadedFileAsync(file, ct);
        if (imgError is not null)
        {
            return imgError;
        }

        var updated = await service.ReplaceImageAsync(id, processed!, CurrentUserId(), ct);
        return updated is null ? NotFoundContent(id) : Ok(updated);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
        return await service.DeleteAsync(id, ct) ? NoContent() : NotFoundContent(id);
    }

    private async Task<(IFormCollection? Form, IActionResult? Error)> ReadMultipartFormAsync(CancellationToken ct)
    {
        if (Request.ContentLength > MaxRequestBytes)
        {
            return (null, TooLarge());
        }

        if (!Request.HasFormContentType)
        {
            return (null, ImageProblem(
                StatusCodes.Status400BadRequest,
                ProductImageProblemTypes.Missing,
                "Solicitud inválida",
                "Envía los datos en formato multipart/form-data."));
        }

        try
        {
            var formFeature = new FormFeature(Request, new FormOptions
            {
                MultipartBodyLengthLimit = MaxRequestBytes,
                ValueCountLimit = 64,
            });
            var form = await formFeature.ReadFormAsync(ct);
            return (form, null);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, TooLarge());
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            logger.LogInformation("Formulario de contenido ilegible: {Message}", ex.Message);
            return (null, ImageProblem(
                StatusCodes.Status400BadRequest,
                ProductImageProblemTypes.Corrupt,
                "Formulario incompleto",
                "La carga llegó incompleta. Vuelve a intentarlo."));
        }
    }

    private async Task<(ProcessedImage? Image, IActionResult? Error)> ProcessUploadedFileAsync(IFormFile file, CancellationToken ct)
    {
        if (file.Length > ProductImageProcessor.MaxUploadBytes)
        {
            return (null, TooLarge());
        }

        byte[] rawBytes;
        await using (var buffer = new MemoryStream((int)file.Length))
        {
            await file.CopyToAsync(buffer, ct);
            rawBytes = buffer.ToArray();
        }

        try
        {
            var processed = await processor.ProcessAsync(rawBytes, ProductImageProcessor.BannerOutputMaxSide, ct);
            return (processed, null);
        }
        catch (InvalidProductImageException ex)
        {
            var status = ex.ProblemType == ProductImageProblemTypes.TooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest;
            return (null, ImageProblem(status, ex.ProblemType, "Imagen no válida", ex.Message));
        }
    }

    private Guid? CurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private ObjectResult TooLarge() =>
        ImageProblem(
            StatusCodes.Status413PayloadTooLarge,
            ProductImageProblemTypes.TooLarge,
            "Imagen demasiado grande",
            $"La imagen pesa más de {ProductImageProcessor.MaxUploadBytes / (1024 * 1024)} MB.");

    private ObjectResult NotFoundContent(Guid id) =>
        Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Contenido no encontrado",
            detail: $"No existe un elemento de contenido con id '{id}'.");

    private ObjectResult ImageProblem(int statusCode, string type, string title, string detail) =>
        Problem(statusCode: statusCode, type: type, title: title, detail: detail);
}
