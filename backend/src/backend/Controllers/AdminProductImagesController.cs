using System.Security.Claims;
using backend.Auth;
using backend.Images;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// Imagen de un producto desde la administración (US-16). Exige rol Admin y el privilegio
/// <c>catalog:images:manage</c>; PUT, PATCH y DELETE pasan además por <see cref="CsrfValidationFilter"/>.
/// Las rutas usan el id del producto, nunca el código de Aspel.
/// </summary>
[ApiController]
[Route("api/admin/products/{productId:guid}/image")]
[RequireAdminPermission(AppPermissions.ProductImagesManage)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminProductImagesController(
    ProductImageService images,
    ProductImageProcessor processor,
    ILogger<AdminProductImagesController> logger) : ControllerBase
{
    private const string FileField = "file";
    private const string AltTextField = "altText";

    /// <summary>Margen para los límites y encabezados del multipart, además del archivo.</summary>
    private const long MultipartOverheadBytes = 64 * 1024;

    private const long MaxRequestBytes = ProductImageProcessor.MaxUploadBytes + MultipartOverheadBytes;

    /// <summary>Metadatos de la imagen actual del producto.</summary>
    [HttpGet]
    [ProducesResponseType<AdminProductImageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid productId, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";

        var image = await images.GetAsync(productId, ct);
        return image is null ? NoImage(productId) : Ok(image);
    }

    /// <summary>Bytes de la imagen actual, aunque el producto esté oculto (vista previa del panel). Sin caché.</summary>
    [HttpGet("content")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetContent(Guid productId, CancellationToken ct)
    {
        var content = await images.GetContentAsync(productId, ct);
        if (content is null)
        {
            Response.Headers.CacheControl = "no-store";
            return NoImage(productId);
        }

        ImageResponseHeaders.Apply(Response, ImageResponseHeaders.PrivateNoStoreCacheControl);
        return File(content.Content, content.MimeType);
    }

    /// <summary>
    /// Crea o reemplaza la imagen. <c>multipart/form-data</c> con <c>file</c> (JPEG, PNG o WebP, hasta 5 MB) y
    /// <c>altText</c> opcional (hasta 255 caracteres; vacío lo quita; si no se envía, al reemplazar se conserva).
    /// La imagen se valida por su contenido, se reduce a 800 px y se guarda como WebP sin metadatos.
    /// </summary>
    [HttpPut]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [DisableFormValueModelBinding]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<AdminProductImageDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<AdminProductImageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Put(Guid productId, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";

        // Antes de leer el cuerpo: un archivo demasiado grande se rechaza sin recibirlo entero.
        if (Request.ContentLength > MaxRequestBytes)
        {
            return TooLarge();
        }

        // El formulario se lee aquí y no por enlace de modelo, para distinguir un cuerpo demasiado grande (413) de uno
        // cortado (400): el reenvío de Next.js corta en silencio los cuerpos de más de 10 MB.
        IFormCollection form;
        try
        {
            form = await Request.ReadFormAsync(ct);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TooLarge();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            logger.LogInformation("Formulario de imagen ilegible para el producto {ProductId}: {Message}", productId, ex.Message);
            return ImageProblem(
                StatusCodes.Status400BadRequest,
                ProductImageProblemTypes.Corrupt,
                "Formulario incompleto",
                "El archivo llegó incompleto. Vuelve a intentarlo.");
        }

        var file = form.Files.GetFile(FileField);
        if (file is null || file.Length == 0)
        {
            return ImageProblem(
                StatusCodes.Status400BadRequest,
                ProductImageProblemTypes.Missing,
                "Falta la imagen",
                $"Envía la imagen en el campo '{FileField}'.");
        }

        if (file.Length > ProductImageProcessor.MaxUploadBytes)
        {
            return TooLarge();
        }

        var altTextProvided = form.ContainsKey(AltTextField);
        if (!ProductImageService.TryNormalizeAltText(form[AltTextField].ToString(), out var altText))
        {
            return AltTextTooLong();
        }

        if (!await images.ProductExistsAsync(productId, ct))
        {
            return ProductNotFound(productId);
        }

        byte[] input;
        await using (var stream = file.OpenReadStream())
        {
            using var buffer = new MemoryStream((int)file.Length);
            await stream.CopyToAsync(buffer, ct);
            input = buffer.ToArray();
        }

        ProcessedImage processed;
        try
        {
            processed = await processor.ProcessAsync(input, ct);
        }
        catch (InvalidProductImageException ex)
        {
            return ex.ProblemType == ProductImageProblemTypes.TooLarge
                ? TooLarge()
                : ImageProblem(StatusCodes.Status400BadRequest, ex.ProblemType, "Imagen no válida", ex.Message);
        }

        var result = await images.UpsertAsync(productId, processed, altText, altTextProvided, CurrentUserId(), ct);
        if (!result.ProductFound || result.Image is null)
        {
            return ProductNotFound(productId);
        }

        logger.LogInformation(
            "Imagen del producto {ProductId} {Action}: {Width}x{Height}, {Bytes} bytes ({InputBytes} recibidos).",
            productId,
            result.Created ? "creada" : "reemplazada",
            processed.Width,
            processed.Height,
            processed.Content.Length,
            input.Length);

        return result.Created
            ? Created($"/api/admin/products/{productId:D}/image", result.Image)
            : Ok(result.Image);
    }

    /// <summary>Cambia el texto alternativo de la imagen actual.</summary>
    [HttpPatch]
    [ProducesResponseType<AdminProductImageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> PatchAltText(
        Guid productId,
        [FromBody] UpdateProductImageAltRequest request,
        CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";

        if (!ProductImageService.TryNormalizeAltText(request.AltText, out var altText))
        {
            return AltTextTooLong();
        }

        var image = await images.UpdateAltTextAsync(productId, altText, ct);
        if (image is not null)
        {
            return Ok(image);
        }

        return await images.ProductExistsAsync(productId, ct) ? NoImage(productId) : ProductNotFound(productId);
    }

    /// <summary>Quita la imagen; el producto vuelve a mostrar la imagen genérica. Idempotente.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid productId, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";

        if (!await images.ProductExistsAsync(productId, ct))
        {
            return ProductNotFound(productId);
        }

        if (await images.DeleteAsync(productId, ct) > 0)
        {
            logger.LogInformation("Imagen del producto {ProductId} quitada.", productId);
        }

        return NoContent();
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private ObjectResult TooLarge() =>
        ImageProblem(
            StatusCodes.Status413PayloadTooLarge,
            ProductImageProblemTypes.TooLarge,
            "Imagen demasiado grande",
            $"La imagen pesa más de {ProductImageProcessor.MaxUploadBytes / (1024 * 1024)} MB.");

    private ActionResult AltTextTooLong()
    {
        ModelState.AddModelError(
            AltTextField,
            $"El texto alternativo admite como máximo {ProductImageService.MaxAltTextLength} caracteres.");
        return ValidationProblem(ModelState);
    }

    private ObjectResult ProductNotFound(Guid productId) =>
        Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Producto no encontrado",
            detail: $"No existe un producto con id '{productId}'.");

    private ObjectResult NoImage(Guid productId) =>
        Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Sin imagen",
            detail: $"El producto '{productId}' no tiene imagen.");

    private ObjectResult ImageProblem(int status, string type, string title, string detail) =>
        Problem(statusCode: status, type: type, title: title, detail: detail);
}
