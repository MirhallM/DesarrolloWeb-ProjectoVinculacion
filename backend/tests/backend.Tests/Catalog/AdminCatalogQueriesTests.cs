using backend.Catalog;
using backend.Data.Entities;

namespace backend.Tests.Catalog;

public sealed class AdminCatalogQueriesTests
{
    [Theory]
    [InlineData(true, 45.50, "Leche Entera 1 L", AdminProductVisibilityStatuses.Visible)]
    [InlineData(false, 45.50, "Leche Entera 1 L", AdminProductVisibilityStatuses.Inactive)]
    [InlineData(true, 0.00, "Leche Entera 1 L", AdminProductVisibilityStatuses.MissingPrice)]
    [InlineData(true, -5.00, "Leche Entera 1 L", AdminProductVisibilityStatuses.MissingPrice)]
    [InlineData(true, 100_000.00, "Leche Entera 1 L", AdminProductVisibilityStatuses.SuspiciousPrice)]
    [InlineData(true, 45.50, "   ", AdminProductVisibilityStatuses.EmptyName)]
    public void VisibilityStatuses_clasifica_motivo_exacto_de_visibilidad_u_ocultamiento(
        bool isActive,
        decimal price,
        string displayName,
        string expectedStatus)
    {
        var status = AdminProductVisibilityStatuses.Resolve(isActive, price, displayName);

        Assert.Equal(expectedStatus, status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public void TryNormalizeSearch_vacio_devuelve_busqueda_inactiva(string? raw)
    {
        var ok = AdminProductSearch.TryNormalizeSearch(raw, out var search, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.False(search.HasSearch);
        Assert.Empty(search.Terms);
    }

    [Fact]
    public void TryNormalizeSearch_acepta_1_caracter_y_conserva_espacios_iniciales_para_codigos_aspel()
    {
        Assert.True(AdminProductSearch.TryNormalizeSearch("7", out var singleChar, out _));
        Assert.True(singleChar.HasSearch);
        Assert.Equal("7", singleChar.CollapsedText);
        Assert.Equal("%7%", singleChar.CodeContainsPattern);

        // En Aspel SAE "  2050000117121" y "2050000117121" son códigos distintos: RawText conserva el prefijo de espacios.
        Assert.True(AdminProductSearch.TryNormalizeSearch("  2050000117121  ", out var spacedCode, out _));
        Assert.Equal("  2050000117121", spacedCode.RawText);
        Assert.Equal("2050000117121", spacedCode.CollapsedText);
        Assert.Equal("2050000117121%", spacedCode.CodePrefixPattern);
    }

    [Fact]
    public void TryNormalizeSearch_escapa_comodines_y_rechaza_entradas_excesivas()
    {
        Assert.True(AdminProductSearch.TryNormalizeSearch(@"100% pura_1\2", out var escaped, out _));
        Assert.Equal(@"%100\% pura\_1\\2%", escaped.CodeContainsPattern);
        Assert.Equal([@"100\%", @"pura\_1\\2"], escaped.Terms);

        Assert.False(AdminProductSearch.TryNormalizeSearch(new string('a', 101), out _, out var lengthError));
        Assert.NotNull(lengthError);

        Assert.False(AdminProductSearch.TryNormalizeSearch("u d t c q s x", out _, out var termsError));
        Assert.NotNull(termsError);
    }

    [Theory]
    [InlineData(null, AdminVisibilityFilter.All)]
    [InlineData("all", AdminVisibilityFilter.All)]
    [InlineData("VISIBLE", AdminVisibilityFilter.Visible)]
    [InlineData("hidden", AdminVisibilityFilter.Hidden)]
    public void TryParseVisibility_interpreta_valores_validos_y_rechaza_invalidos(
        string? raw,
        AdminVisibilityFilter expected)
    {
        Assert.True(AdminProductSearch.TryParseVisibility(raw, out var actual, out var error));
        Assert.Null(error);
        Assert.Equal(expected, actual);

        Assert.False(AdminProductSearch.TryParseVisibility("otro", out _, out var invalidError));
        Assert.NotNull(invalidError);
    }

    [Fact]
    public void TryNormalizeSort_aplica_valores_predeterminados_y_valida_combinaciones()
    {
        Assert.True(AdminProductSearch.TryNormalizeSort(null, null, hasSearch: false, out var sortNoSearch, out var descNoSearch, out _, out _));
        Assert.Equal("name", sortNoSearch);
        Assert.False(descNoSearch);

        Assert.True(AdminProductSearch.TryNormalizeSort(null, null, hasSearch: true, out var sortSearch, out var descSearch, out _, out _));
        Assert.Equal("relevance", sortSearch);
        Assert.True(descSearch);

        Assert.True(AdminProductSearch.TryNormalizeSort("synced", null, hasSearch: false, out var sortSynced, out var descSynced, out _, out _));
        Assert.Equal("synced", sortSynced);
        Assert.True(descSynced);

        Assert.False(AdminProductSearch.TryNormalizeSort("relevance", null, hasSearch: false, out _, out _, out var relWithoutSearchErr, out _));
        Assert.NotNull(relWithoutSearchErr);

        Assert.False(AdminProductSearch.TryNormalizeSort("relevance", "asc", hasSearch: true, out _, out _, out _, out var relAscErr));
        Assert.NotNull(relAscErr);

        Assert.False(AdminProductSearch.TryNormalizeSort("invalido", "asc", hasSearch: false, out _, out _, out var badSortErr, out _));
        Assert.NotNull(badSortErr);
    }

    [Fact]
    public void ApplyAdminFilters_y_ProjectToAdminDto_reparten_visibles_y_ocultos_y_protegen_publicUrl_de_ocultos()
    {
        var category = new Category { Id = Guid.NewGuid(), Name = "Lácteos", Slug = "lacteos", Position = 1 };
        var syncedAt = new DateTime(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);
        const string sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        var visibleWithImage = new Product
        {
            Id = Guid.NewGuid(),
            Code = "  2050000117121",
            Description = "LECHE ENT LEYDE 1LT",
            DisplayName = "Leche Entera Leyde 1 L",
            CategoryId = category.Id,
            Category = category,
            PublicPrice = 38.50m,
            Stock = 14.5m,
            IsActive = true,
            SyncedAt = syncedAt,
        };

        var hiddenInactiveWithImage = new Product
        {
            Id = Guid.NewGuid(),
            Code = "2050000117121",
            Description = "QUESO CREMA BAJA",
            DisplayName = "Queso Crema Baja",
            CategoryId = category.Id,
            Category = category,
            PublicPrice = 52.00m,
            Stock = 0m,
            IsActive = false,
            SyncedAt = syncedAt,
        };

        var visibleWithoutImage = new Product
        {
            Id = Guid.NewGuid(),
            Code = "DEV-003",
            Description = "YOGURT NATURAL",
            DisplayName = "Yogurt Natural",
            CategoryId = category.Id,
            Category = category,
            PublicPrice = 24.00m,
            Stock = -2m,
            IsActive = true,
            SyncedAt = syncedAt,
        };

        var products = new[] { visibleWithImage, hiddenInactiveWithImage, visibleWithoutImage }.AsQueryable();
        var images = new[]
        {
            new ProductImage
            {
                Id = Guid.NewGuid(),
                ProductId = visibleWithImage.Id,
                ContentSha256 = sha,
                AltText = "Caja de leche",
                Width = 800,
                Height = 600,
                FileSizeBytes = 42_000,
                MimeType = "image/webp",
                UpdatedAt = syncedAt,
            },
            new ProductImage
            {
                Id = Guid.NewGuid(),
                ProductId = hiddenInactiveWithImage.Id,
                ContentSha256 = sha,
                AltText = null,
                Width = 640,
                Height = 640,
                FileSizeBytes = 31_000,
                MimeType = "image/webp",
                UpdatedAt = syncedAt,
            },
        }.AsQueryable();

        var onlyVisible = products
            .ApplyAdminFilters(images, null, AdminVisibilityFilter.Visible, null, null, AdminNormalizedSearch.None)
            .ToList();
        var onlyHidden = products
            .ApplyAdminFilters(images, null, AdminVisibilityFilter.Hidden, null, null, AdminNormalizedSearch.None)
            .ToList();
        var withoutImage = products
            .ApplyAdminFilters(images, null, AdminVisibilityFilter.All, hasImage: false, available: null, AdminNormalizedSearch.None)
            .ToList();

        Assert.Equal(2, onlyVisible.Count);
        Assert.Single(onlyHidden);
        Assert.Equal(hiddenInactiveWithImage.Id, onlyHidden[0].Id);
        Assert.Single(withoutImage);
        Assert.Equal(visibleWithoutImage.Id, withoutImage[0].Id);

        var projected = products
            .ApplyAdminSort("code", descending: false, AdminNormalizedSearch.None)
            .ProjectToAdminDto(images)
            .ToList();

        var dtoVisible = projected.Single(p => p.Id == visibleWithImage.Id);
        Assert.Equal("  2050000117121", dtoVisible.Code);
        Assert.Equal("LECHE ENT LEYDE 1LT", dtoVisible.Description);
        Assert.Equal(14.5m, dtoVisible.Stock);
        Assert.True(dtoVisible.IsVisible);
        Assert.Equal(AdminProductVisibilityStatuses.Visible, dtoVisible.VisibilityStatus);
        Assert.NotNull(dtoVisible.Image);
        Assert.Contains($"/api/admin/products/{visibleWithImage.Id:D}/image/content?v={sha}", dtoVisible.Image.Url);
        Assert.Equal($"/api/products/{visibleWithImage.Id:D}/image/{sha}", dtoVisible.Image.PublicUrl);

        // El producto oculto conserva su URL de administración para previsualizarlo en el panel, pero no expone PublicUrl.
        var dtoHidden = projected.Single(p => p.Id == hiddenInactiveWithImage.Id);
        Assert.False(dtoHidden.IsVisible);
        Assert.Equal(AdminProductVisibilityStatuses.Inactive, dtoHidden.VisibilityStatus);
        Assert.NotNull(dtoHidden.Image);
        Assert.Contains($"/api/admin/products/{hiddenInactiveWithImage.Id:D}/image/content?v={sha}", dtoHidden.Image.Url);
        Assert.Null(dtoHidden.Image.PublicUrl);
    }

    [Fact]
    public void WhereFeatured_y_OrderByFeaturedPosition_filtran_y_ordenan_como_la_pagina_principal()
    {
        var category = new Category { Id = Guid.NewGuid(), Name = "Lácteos", Slug = "lacteos", Position = 1 };
        Product NewProduct(string code, string name) => new()
        {
            Id = Guid.NewGuid(),
            Code = code,
            Description = name.ToUpperInvariant(),
            DisplayName = name,
            CategoryId = category.Id,
            Category = category,
            PublicPrice = 10m,
            Stock = 5m,
            IsActive = true,
            SyncedAt = DateTime.UtcNow,
        };

        var activeSecond = NewProduct("A-1", "Arroz");
        var activeFirst = NewProduct("Z-1", "Zanahoria");
        var inactive = NewProduct("B-1", "Banano");
        var notFeatured = NewProduct("C-1", "Café");

        var products = new[] { activeSecond, activeFirst, inactive, notFeatured }.AsQueryable();
        var featured = new[]
        {
            new FeaturedProduct { Id = Guid.NewGuid(), ProductId = activeSecond.Id, Position = 2, IsActive = true },
            new FeaturedProduct { Id = Guid.NewGuid(), ProductId = activeFirst.Id, Position = 1, IsActive = true },
            new FeaturedProduct { Id = Guid.NewGuid(), ProductId = inactive.Id, Position = 1, IsActive = false },
        }.AsQueryable();

        var onlyFeatured = products
            .WhereFeatured(featured, isFeatured: true)
            .OrderByFeaturedPosition(featured)
            .Select(p => p.Id)
            .ToList();

        Assert.Equal([activeFirst.Id, activeSecond.Id, inactive.Id], onlyFeatured);

        var withoutFeatured = products.WhereFeatured(featured, isFeatured: false).ToList();
        Assert.Equal(notFeatured.Id, Assert.Single(withoutFeatured).Id);
    }
}
