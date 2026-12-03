using backend.Auth;
using backend.Featured;
using backend.Images;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// Administración de productos destacados y su orden en el catálogo (<c>featured_products</c>, US-18).
/// Exige rol <c>Admin</c> y privilegio <c>catalog:featured:manage</c>.
/// </summary>
[ApiController]
[Route("api/admin/featured")]
[RequireAdminPermission(AppPermissions.FeaturedProductsManage)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminFeaturedController(FeaturedProductsService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AdminFeaturedProductDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminFeaturedProductDto>>> List(CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
        return Ok(await service.ListAdminAsync(ct));
    }

    [HttpPost("{productId:guid}")]
    [ProducesResponseType<AdminFeaturedProductDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Add(
        Guid productId,
        AddFeaturedProductRequest? request = null,
        CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
        var result = await service.AddAsync(productId, request ?? new AddFeaturedProductRequest(), ct);
        return ToResponse(result, $"/api/admin/featured/{productId}");
    }

    [HttpPatch("{productId:guid}")]
    [ProducesResponseType<AdminFeaturedProductDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid productId,
        UpdateFeaturedProductRequest request,
        CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
        return ToResponse(await service.UpdateAsync(productId, request, ct));
    }

    [HttpPut("order")]
    [ProducesResponseType<IReadOnlyList<AdminFeaturedProductDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Reorder(
        ReorderFeaturedProductsRequest request,
        CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
        return ToResponse(await service.ReorderActiveAsync(request, ct));
    }

    [HttpDelete("{productId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid productId, CancellationToken ct = default)
    {
        Response.Headers.CacheControl = ImageResponseHeaders.PrivateNoStoreCacheControl;
        return ToResponse(await service.DeleteAsync(productId, ct));
    }

    private IActionResult ToResponse(FeaturedResult result, string? createdLocation = null) => result.Kind switch
    {
        FeaturedResultKind.Ok => Ok(result.Body),
        FeaturedResultKind.Created => Created(createdLocation ?? string.Empty, result.Body),
        FeaturedResultKind.NoContent => NoContent(),
        _ => Problem(
            statusCode: result.Kind switch
            {
                FeaturedResultKind.BadRequest => StatusCodes.Status400BadRequest,
                FeaturedResultKind.NotFound => StatusCodes.Status404NotFound,
                _ => StatusCodes.Status409Conflict,
            },
            type: result.ProblemType,
            title: result.Title,
            detail: result.Detail),
    };
}
