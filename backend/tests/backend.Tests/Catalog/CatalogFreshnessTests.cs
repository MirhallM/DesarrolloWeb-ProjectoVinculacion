using backend.Catalog;
using backend.Data.Entities;

namespace backend.Tests.Catalog;

public sealed class CatalogFreshnessTests
{
    private static readonly DateTime ReferenceNowUtc = new(2026, 12, 1, 18, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void Evaluate_sin_sincronizacion_previa_marca_datos_como_desactualizados()
    {
        var result = CatalogFreshness.Evaluate(lastSyncedAt: null, ReferenceNowUtc, staleAfterMinutes: 45);

        Assert.Null(result.LastSyncedAt);
        Assert.True(result.IsStale);
        Assert.Equal(45, result.StaleAfterMinutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(45)]
    public void Evaluate_dentro_del_umbral_incluyendo_el_borde_exacto_no_marca_desactualizado(int minutesAgo)
    {
        var syncedAt = ReferenceNowUtc.AddMinutes(-minutesAgo);

        var result = CatalogFreshness.Evaluate(syncedAt, ReferenceNowUtc, staleAfterMinutes: 45);

        Assert.Equal(syncedAt, result.LastSyncedAt);
        Assert.Equal(DateTimeKind.Utc, result.LastSyncedAt!.Value.Kind);
        Assert.False(result.IsStale);
        Assert.Equal(45, result.StaleAfterMinutes);
    }

    [Theory]
    [InlineData(45 * 60 + 1)]
    [InlineData(120 * 60)]
    public void Evaluate_pasado_el_umbral_marca_como_desactualizado(int secondsAgo)
    {
        var syncedAt = ReferenceNowUtc.AddSeconds(-secondsAgo);

        var result = CatalogFreshness.Evaluate(syncedAt, ReferenceNowUtc, staleAfterMinutes: 45);

        Assert.Equal(syncedAt, result.LastSyncedAt);
        Assert.True(result.IsStale);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Evaluate_con_umbral_no_positivo_aplica_valor_por_defecto(int invalidThreshold)
    {
        var syncedAt = ReferenceNowUtc.AddMinutes(-30);

        var result = CatalogFreshness.Evaluate(syncedAt, ReferenceNowUtc, invalidThreshold);

        Assert.Equal(CatalogFreshness.DefaultStaleAfterMinutes, result.StaleAfterMinutes);
        Assert.False(result.IsStale);
    }

    [Fact]
    public void Evaluate_normaliza_fechas_sin_zona_a_utc()
    {
        var unspecifiedSync = new DateTime(2026, 12, 1, 18, 15, 0, DateTimeKind.Unspecified);
        var unspecifiedNow = new DateTime(2026, 12, 1, 18, 30, 0, DateTimeKind.Unspecified);

        var result = CatalogFreshness.Evaluate(unspecifiedSync, unspecifiedNow, staleAfterMinutes: 45);

        Assert.NotNull(result.LastSyncedAt);
        Assert.Equal(DateTimeKind.Utc, result.LastSyncedAt.Value.Kind);
        Assert.False(result.IsStale);
    }

    [Fact]
    public void SelectLastSuccessfulSyncUtc_elige_la_ultima_corrida_exitosa_full_o_unchanged_e_ignora_fallidas_o_en_curso()
    {
        var fullOk = ReferenceNowUtc.AddMinutes(-30);
        var unchangedOk = ReferenceNowUtc.AddMinutes(-15);
        var laterFailed = ReferenceNowUtc.AddMinutes(-5);
        var laterRunning = ReferenceNowUtc.AddMinutes(-1);

        var runs = new[]
        {
            new SyncRun
            {
                Id = Guid.NewGuid(),
                Status = SyncRunStatuses.Succeeded,
                Mode = SyncRunModes.Full,
                StartedAt = fullOk.AddSeconds(-5),
                FinishedAt = fullOk
            },
            new SyncRun
            {
                Id = Guid.NewGuid(),
                Status = SyncRunStatuses.Succeeded,
                Mode = SyncRunModes.Unchanged,
                StartedAt = unchangedOk,
                FinishedAt = unchangedOk
            },
            new SyncRun
            {
                Id = Guid.NewGuid(),
                Status = SyncRunStatuses.Failed,
                Mode = SyncRunModes.Full,
                StartedAt = laterFailed.AddSeconds(-4),
                FinishedAt = laterFailed
            },
            new SyncRun
            {
                Id = Guid.NewGuid(),
                Status = SyncRunStatuses.Running,
                Mode = SyncRunModes.Full,
                StartedAt = laterRunning,
                FinishedAt = null
            }
        };

        var selected = runs.AsQueryable().SelectLastSuccessfulSyncUtc().FirstOrDefault();

        Assert.Equal(unchangedOk, selected);
    }

    [Fact]
    public void SelectLastSuccessfulSyncUtc_devuelve_null_cuando_solo_hay_corridas_fallidas_o_en_curso()
    {
        var runs = new[]
        {
            new SyncRun
            {
                Id = Guid.NewGuid(),
                Status = SyncRunStatuses.Failed,
                Mode = SyncRunModes.Full,
                StartedAt = ReferenceNowUtc.AddMinutes(-10),
                FinishedAt = ReferenceNowUtc.AddMinutes(-9)
            },
            new SyncRun
            {
                Id = Guid.NewGuid(),
                Status = SyncRunStatuses.Running,
                Mode = SyncRunModes.Full,
                StartedAt = ReferenceNowUtc.AddMinutes(-2),
                FinishedAt = null
            }
        };

        var selected = runs.AsQueryable().SelectLastSuccessfulSyncUtc().FirstOrDefault();

        Assert.Null(selected);
    }
}
