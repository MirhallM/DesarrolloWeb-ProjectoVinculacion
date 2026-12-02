using backend.Catalog;
using backend.Data;
using backend.Sync;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Controllers;

/// <summary>
/// Endpoints públicos de estado general del catálogo (US-12).
/// </summary>
[ApiController]
[Route("api/catalog")]
public sealed class CatalogController(
    AppDbContext db,
    IOptions<SyncOptions> syncOptions,
    TimeProvider clock) : ControllerBase
{
    /// <summary>
    /// Devuelve la fecha de la última sincronización exitosa de existencias y si los datos están desactualizados.
    /// Solo considera corridas con <c>status = 'succeeded'</c> (completas o sin cambios), nunca intentos fallidos ni en curso.
    /// </summary>
    [HttpGet("status")]
    [ProducesResponseType<PublicCatalogStatusDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicCatalogStatusDto>> GetStatus(CancellationToken ct = default)
    {
        Response.Headers.CacheControl = "no-store";

        var lastSyncedAt = await db.SyncRuns
            .AsNoTracking()
            .GetLastSuccessfulSyncUtcAsync(ct);

        var status = CatalogFreshness.Evaluate(
            lastSyncedAt,
            clock.GetUtcNow().UtcDateTime,
            syncOptions.Value.StaleAfterMinutes);

        return Ok(status);
    }
}
