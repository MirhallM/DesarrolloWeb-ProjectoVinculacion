using backend.Catalog;

namespace backend.Tests.Catalog;

public sealed class CatalogSearchTests
{
    private static NormalizedSearch Normalize(string? raw)
    {
        Assert.True(CatalogSearch.TryNormalize(raw, out var search, out var error), error);
        return search;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData("  a  ")]
    public void Texto_vacio_o_de_menos_de_2_caracteres_no_es_busqueda(string? raw)
    {
        var search = Normalize(raw);

        Assert.False(search.HasSearch);
        Assert.Empty(search.Terms);
    }

    [Fact]
    public void Recorta_y_colapsa_espacios_en_palabras()
    {
        var search = Normalize("  leche    entera  ");

        Assert.Equal("leche entera", search.Text);
        Assert.Equal(["leche", "entera"], search.Terms);
    }

    [Fact]
    public void Dos_caracteres_ya_son_busqueda()
    {
        var search = Normalize("le");

        Assert.True(search.HasSearch);
        Assert.Equal(["le"], search.Terms);
    }

    [Fact]
    public void Una_palabra_de_1_caracter_dentro_de_una_busqueda_mas_larga_se_conserva()
    {
        // "leche 1" debe exigir "leche" y "1", no solo "leche".
        var search = Normalize("leche 1");

        Assert.True(search.HasSearch);
        Assert.Equal("leche 1", search.Text);
        Assert.Equal(["leche", "1"], search.Terms);
    }

    [Fact]
    public void Escapa_los_comodines_de_ILIKE()
    {
        var search = Normalize(@"50% a_b c\d");

        Assert.Equal([@"50\%", @"a\_b", @"c\\d"], search.Terms);
        Assert.Equal(@"%a\_b%", CatalogSearch.ToContainsPattern(search.Terms[1]));
    }

    [Fact]
    public void Rechaza_mas_de_100_caracteres()
    {
        Assert.False(CatalogSearch.TryNormalize(new string('a', CatalogSearch.MaxSearchLength + 1), out _, out var error));
        Assert.NotNull(error);

        Assert.True(CatalogSearch.TryNormalize(new string('a', CatalogSearch.MaxSearchLength), out var ok, out _));
        Assert.True(ok.HasSearch);
    }

    [Fact]
    public void Rechaza_mas_de_6_palabras()
    {
        Assert.True(CatalogSearch.TryNormalize("a1 b2 c3 d4 e5 f6", out var six, out _));
        Assert.Equal(6, six.Terms.Count);

        Assert.False(CatalogSearch.TryNormalize("a1 b2 c3 d4 e5 f6 g7", out _, out var error));
        Assert.NotNull(error);
    }
}
