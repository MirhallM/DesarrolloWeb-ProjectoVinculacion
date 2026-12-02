using backend.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace backend.Catalog;

/// <summary>
/// Reglas de actualidad de las existencias del catálogo público (US-12).
/// </summary>
public static class CatalogFreshness
{
    public const int DefaultStaleAfterMinutes = 45;

    /// <summary>
    /// Garantiza un umbral positivo de desactualización aunque la configuración traiga un valor inválido.
    /// </summary>
    public static int NormalizeStaleAfterMinutes(int configuredMinutes) =>
        configuredMinutes > 0 ? configuredMinutes : DefaultStaleAfterMinutes;

    /// <summary>
    /// Evalúa si las existencias públicas están al día o desactualizadas respecto al reloj UTC actual.
    /// Si nunca hubo una sincronización exitosa (<paramref name="lastSyncedAt"/> es <c>null</c>), se marca como desactualizado.
    /// </summary>
    public static PublicCatalogStatusDto Evaluate(
        DateTime? lastSyncedAt,
        DateTime nowUtc,
        int staleAfterMinutes = DefaultStaleAfterMinutes)
    {
        var effectiveMinutes = NormalizeStaleAfterMinutes(staleAfterMinutes);
        if (lastSyncedAt is null)
        {
            return new PublicCatalogStatusDto(null, IsStale: true, effectiveMinutes);
        }

        var normalizedSyncUtc = EnsureUtc(lastSyncedAt.Value);
        var normalizedNowUtc = EnsureUtc(nowUtc);
        var cutoff = normalizedNowUtc.AddMinutes(-effectiveMinutes);

        return new PublicCatalogStatusDto(
            normalizedSyncUtc,
            IsStale: normalizedSyncUtc < cutoff,
            effectiveMinutes);
    }

    /// <summary>
    /// Selecciona las fechas de cierre (<c>finished_at</c>) de las sincronizaciones exitosas (<c>status = 'succeeded'</c>)
    /// ordenadas de la más reciente a la más antigua, abarcando tanto corridas completas (<c>full</c>) como sin cambios
    /// (<c>unchanged</c>) e ignorando intentos fallidos o en curso. Aprovecha el índice compuesto <c>(status, finished_at)</c>.
    /// </summary>
    public static IQueryable<DateTime?> SelectLastSuccessfulSyncUtc(this IQueryable<SyncRun> syncRuns) =>
        syncRuns
            .Where(r => r.Status == SyncRunStatuses.Succeeded && r.FinishedAt != null)
            .OrderByDescending(r => r.FinishedAt)
            .Select(r => r.FinishedAt);

    /// <summary>
    /// Obtiene la fecha de cierre (<c>finished_at</c>) de la última sincronización exitosa (<c>status = 'succeeded'</c>).
    /// </summary>
    public static Task<DateTime?> GetLastSuccessfulSyncUtcAsync(
        this IQueryable<SyncRun> syncRuns,
        CancellationToken ct = default) =>
        syncRuns
            .SelectLastSuccessfulSyncUtc()
            .FirstOrDefaultAsync(ct);

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
