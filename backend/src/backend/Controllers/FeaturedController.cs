using backend.Featured;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// Endpoint público de productos destacados activos y visibles (<c>featured_products</c>, US-18).
/// </summary>
[ApiController]
[Route("api/featured")]
public sealed class FeaturedController(FeaturedProductsService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PublicFeaturedProductDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PublicFeaturedProductDto>>> GetFeatured(CancellationToken ct = default)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await service.ListPublicAsync(ct));
    }
}
