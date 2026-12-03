using backend.Auth;
using backend.Content;
using backend.Controllers;
using backend.Data.Entities;

namespace backend.Tests.Content;

public sealed class SiteContentRulesTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 2, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Controlador_admin_exige_privilegio_SiteContentManage()
    {
        var attribute = typeof(AdminSiteContentController)
            .GetCustomAttributes(typeof(RequireAdminPermissionAttribute), inherit: true)
            .Cast<RequireAdminPermissionAttribute>()
            .SingleOrDefault();

        Assert.NotNull(attribute);
        Assert.Equal(AppPermissions.SiteContentManage, attribute.RequiredPermission);
    }

    [Theory]
    [InlineData("banner", SiteContentTypes.Banner)]
    [InlineData("  PROMOTION ", SiteContentTypes.Promotion)]
    public void TryNormalizeContentType_acepta_banner_y_promotion_y_rechaza_otros(string raw, string expected)
    {
        Assert.True(SiteContentRules.TryNormalizeContentType(raw, out var actual, out var error));
        Assert.Null(error);
        Assert.Equal(expected, actual);

        Assert.False(SiteContentRules.TryNormalizeContentType("video", out _, out var badError));
        Assert.NotNull(badError);
    }

    [Fact]
    public void TryValidateFields_rechaza_titulo_vacio_orden_menor_a_uno_y_fin_anterior_a_inicio()
    {
        var ok = SiteContentRules.TryValidateFields(
            rawTitle: "   ",
            rawBody: null,
            rawCtaText: null,
            displayOrder: 0,
            startAt: NowUtc,
            endAt: NowUtc.AddMinutes(-5),
            out _,
            out _,
            out _,
            out _,
            out _,
            out var errors);

        Assert.False(ok);
        Assert.Contains("title", errors.Keys);
        Assert.Contains("displayOrder", errors.Keys);
        Assert.Contains("endAt", errors.Keys);
    }

    [Fact]
    public void TryValidateFields_rechaza_fechas_iguales_y_normaliza_fechas_validas_a_utc()
    {
        var sameDatesOk = SiteContentRules.TryValidateFields(
            "Promo",
            "Detalle",
            "Ver",
            1,
            NowUtc,
            NowUtc,
            out _,
            out _,
            out _,
            out _,
            out _,
            out var sameErrors);

        Assert.False(sameDatesOk);
        Assert.Contains("endAt", sameErrors.Keys);

        var validOk = SiteContentRules.TryValidateFields(
            "  Semana fresca  ",
            "  Frutas y verduras  ",
            "  Ver ofertas  ",
            2,
            NowUtc.AddDays(-1),
            NowUtc.AddDays(3),
            out var title,
            out var body,
            out var cta,
            out var startUtc,
            out var endUtc,
            out var validErrors);

        Assert.True(validOk);
        Assert.Empty(validErrors);
        Assert.Equal("Semana fresca", title);
        Assert.Equal("Frutas y verduras", body);
        Assert.Equal("Ver ofertas", cta);
        Assert.Equal(DateTimeKind.Utc, startUtc!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, endUtc!.Value.Kind);
    }

    [Fact]
    public void IsCurrentlyPublished_evalua_activacion_y_ventana_de_vigencia()
    {
        Assert.True(SiteContentRules.IsCurrentlyPublished(true, null, null, NowUtc));
        Assert.True(SiteContentRules.IsCurrentlyPublished(true, NowUtc.AddMinutes(-1), NowUtc.AddMinutes(1), NowUtc));
        Assert.False(SiteContentRules.IsCurrentlyPublished(false, null, null, NowUtc));
        Assert.False(SiteContentRules.IsCurrentlyPublished(true, NowUtc.AddMinutes(1), null, NowUtc));
        Assert.False(SiteContentRules.IsCurrentlyPublished(true, null, NowUtc, NowUtc));
        Assert.False(SiteContentRules.IsCurrentlyPublished(true, null, NowUtc.AddMinutes(-1), NowUtc));
    }
}
