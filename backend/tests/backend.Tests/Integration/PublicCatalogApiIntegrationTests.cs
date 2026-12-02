using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Catalog;
using backend.Data.Entities;
using backend.Data.Seed;
using backend.Images;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Integration;

/// <summary>
/// Pruebas de integración contra PostgreSQL real para los endpoints públicos de consulta (US-08).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PublicCatalogApiIntegrationTests : IAsyncLifetime
{
    private TempDatabase? _database;
    private WebApplicationFactory<Program>? _factory;
    private HttpClient? _client;

    public async ValueTask InitializeAsync()
    {
        if (!IntegrationEnvironment.IsConfigured)
        {
            return;
        }

        _database = await TempDatabase.CreateAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:DefaultConnection", _database.ConnectionString));
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task GetProducts_pagina_ordena_y_excluye_productos_ocultos_y_campos_privados()
    {
        var seed = await SeedCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        // 1. Consulta por defecto: page=1, pageSize=24, sort=name asc
        var defaultResponse = await _client!.GetAsync("/api/products", ct);
        Assert.Equal(HttpStatusCode.OK, defaultResponse.StatusCode);

        var rawJson = await defaultResponse.Content.ReadAsStringAsync(ct);
        AssertNoSensitiveFields(rawJson);

        var pageResult = JsonSerializer.Deserialize<PagedResult<PublicProductDto>>(rawJson, JsonOptions)!;
        Assert.Equal(1, pageResult.Page);
        Assert.Equal(24, pageResult.PageSize);
        Assert.Equal(4, pageResult.TotalCount);
        Assert.Equal(4, pageResult.Items.Count);
        Assert.Equal(["Agua Pura 1 L", "Arroz Blanco 2 lb", "Leche Entera 1 L", "Producto Sin Categoría"],
            pageResult.Items.Select(x => x.Name).ToArray());

        // Verificar precios (2 decimales), disponibilidad e imageUrl
        var agua = pageResult.Items.Single(x => x.Id == seed.VisibleWithImageId);
        Assert.Equal(18.50m, agua.Price);
        Assert.True(agua.Available);
        Assert.Equal("bebidas", agua.Category.Slug);
        Assert.Equal("Bebidas", agua.Category.Name);
        Assert.Equal(ProductImageUrls.Build(agua.Id, AguaImageSha256), agua.ImageUrl);
        Assert.Equal("Botella de agua pura", agua.ImageAlt);

        var arroz = pageResult.Items.Single(x => x.Id == seed.VisibleZeroStockId);
        Assert.False(arroz.Available);
        Assert.Null(arroz.ImageUrl);
        Assert.Null(arroz.ImageAlt);

        var leche = pageResult.Items.Single(x => x.Id == seed.VisibleNegativeStockId);
        Assert.False(leche.Available);

        // 2. Paginación: pageSize=2, page=2
        var paged = await _client.GetFromJsonAsync<PagedResult<PublicProductDto>>(
            "/api/products?page=2&pageSize=2", JsonOptions, ct);
        Assert.NotNull(paged);
        Assert.Equal(2, paged.Page);
        Assert.Equal(2, paged.PageSize);
        Assert.Equal(4, paged.TotalCount);
        Assert.Equal(["Leche Entera 1 L", "Producto Sin Categoría"],
            paged.Items.Select(x => x.Name).ToArray());

        // 3. Ordenamiento por precio descendente
        var byPriceDesc = await _client.GetFromJsonAsync<PagedResult<PublicProductDto>>(
            "/api/products?sort=price&order=desc", JsonOptions, ct);
        Assert.NotNull(byPriceDesc);
        Assert.Equal([75.25m, 45.00m, 32.10m, 18.50m],
            byPriceDesc.Items.Select(x => x.Price).ToArray());
    }

    [PostgresFact]
    public async Task GetProductById_devuelve_200_para_visible_y_404_para_ocultos_o_inexistentes()
    {
        var seed = await SeedCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        // Producto visible -> 200 OK sin campos privados
        var okResponse = await _client!.GetAsync($"/api/products/{seed.VisibleWithImageId}", ct);
        Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);

        var rawJson = await okResponse.Content.ReadAsStringAsync(ct);
        AssertNoSensitiveFields(rawJson);

        var dto = JsonSerializer.Deserialize<PublicProductDto>(rawJson, JsonOptions)!;
        Assert.Equal(seed.VisibleWithImageId, dto.Id);
        Assert.Equal("Agua Pura 1 L", dto.Name);
        Assert.Equal(ProductImageUrls.Build(dto.Id, AguaImageSha256), dto.ImageUrl);

        // Productos ocultos -> 404 ProblemDetails
        foreach (var hiddenId in seed.HiddenIds)
        {
            var hiddenResponse = await _client.GetAsync($"/api/products/{hiddenId}", ct);
            Assert.Equal(HttpStatusCode.NotFound, hiddenResponse.StatusCode);
            Assert.Equal("application/problem+json", hiddenResponse.Content.Headers.ContentType?.MediaType);
        }

        // Id inexistente -> 404 ProblemDetails
        var missingResponse = await _client.GetAsync($"/api/products/{Guid.NewGuid()}", ct);
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [PostgresFact]
    public async Task GetCategories_ordena_por_posicion_con_otros_al_final_y_no_publica_cuantos_productos_tiene()
    {
        await SeedCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        var response = await _client!.GetAsync("/api/categories", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rawJson = await response.Content.ReadAsStringAsync(ct);

        // Cuántos productos hay en cada categoría no se publica (docs/business-rules.md, sección 7).
        Assert.DoesNotContain("count", rawJson, StringComparison.OrdinalIgnoreCase);

        var categories = JsonSerializer.Deserialize<List<PublicCategoryDto>>(rawJson, JsonOptions);
        Assert.NotNull(categories);

        // Orden: abarrotes (pos 1), bebidas (pos 2), lacteos (pos 3), snacks (pos 4, sin visibles), otros (al final).
        // Una categoría sin productos visibles se lista igual.
        Assert.Equal(["abarrotes", "bebidas", "lacteos", "snacks", "otros"], categories.Select(c => c.Slug).ToArray());
    }

    [PostgresFact]
    public async Task DevCatalogSeeder_es_idempotente_y_consulta_productos_reales_desde_api()
    {
        var ct = TestContext.Current.CancellationToken;
        using (var scope = _factory!.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<DevCatalogSeeder>();
            var first = await seeder.SeedAsync(ct);
            Assert.Equal(34, first.Inserted);
            Assert.Equal(0, first.Updated);

            await using var db = _database!.CreateContext();
            var firstVersions = await db.ProductImages.AsNoTracking()
                .ToDictionaryAsync(i => i.ProductId, i => i.ContentSha256, ct);

            var second = await seeder.SeedAsync(ct);
            Assert.Equal(0, second.Inserted);
            Assert.Equal(34, second.Updated);

            // 9 productos con imagen sintética (uno de ellos oculto), guardada en PostgreSQL. Repetir la siembra da las
            // mismas imágenes, así que la URL no cambia.
            var secondVersions = await db.ProductImages.AsNoTracking()
                .ToDictionaryAsync(i => i.ProductId, i => i.ContentSha256, ct);
            Assert.Equal(9, secondVersions.Count);
            Assert.Equal(firstVersions, secondVersions);
            Assert.Equal(9, await db.ProductImageContents.CountAsync(ct));
        }

        // De los 34 registros dev, 4 están ocultos (baja, precio 0, precio sospechoso, nombre vacío) -> 30 visibles
        var result = await _client!.GetFromJsonAsync<PagedResult<PublicProductDto>>(
            "/api/products?pageSize=50", JsonOptions, ct);
        Assert.NotNull(result);
        Assert.Equal(30, result.TotalCount);
        Assert.Equal(30, result.Items.Count);
        Assert.Contains(result.Items, p => p.Available);
        Assert.Contains(result.Items, p => !p.Available);
        Assert.Contains(result.Items, p => p.ImageUrl is null);
        Assert.Contains(result.Items, p => p.ImageUrl is not null);
    }

    // ---- US-11: búsqueda y filtros ----

    [PostgresFact]
    public async Task GetProducts_filtra_por_categoria_y_la_pagina_2_trae_los_productos_correctos()
    {
        await SeedSearchCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        var all = await GetAsync("category=lacteos&pageSize=100");
        Assert.Equal(7, all.TotalCount);
        Assert.All(all.Items, p => Assert.Equal("lacteos", p.Category.Slug));

        // Página 2 con pageSize=3: exactamente los elementos 4 a 6 del listado completo de la misma categoría.
        var page2 = await GetAsync("category=lacteos&pageSize=3&page=2");
        Assert.Equal(7, page2.TotalCount);
        Assert.Equal(all.Items.Skip(3).Take(3).Select(p => p.Id), page2.Items.Select(p => p.Id));

        // Las categorías se resuelven sin distinguir mayúsculas.
        Assert.Equal(7, (await GetAsync("category=LACTEOS")).TotalCount);
    }

    [PostgresFact]
    public async Task GetProducts_filtra_por_disponibilidad_y_los_dos_filtros_reparten_todo_el_catalogo()
    {
        await SeedSearchCatalogAsync();

        var all = await GetAsync("pageSize=100");
        var available = await GetAsync("available=true&pageSize=100");
        var soldOut = await GetAsync("available=false&pageSize=100");

        Assert.All(available.Items, p => Assert.True(p.Available));
        Assert.All(soldOut.Items, p => Assert.False(p.Available));
        Assert.Equal(available.TotalCount, available.Items.Count);
        Assert.Equal(all.TotalCount, available.TotalCount + soldOut.TotalCount);
        Assert.Equal(2, soldOut.TotalCount);
    }

    [PostgresFact]
    public async Task GetProducts_busca_sin_distinguir_mayusculas_acentos_ni_orden_de_palabras()
    {
        await SeedSearchCatalogAsync();

        var lower = await GetAsync("search=leche&pageSize=100");
        var upper = await GetAsync("search=LECHE&pageSize=100");
        Assert.Equal(4, lower.TotalCount);
        Assert.Equal(lower.Items.Select(p => p.Id), upper.Items.Select(p => p.Id));

        Assert.Contains((await GetAsync("search=azucar")).Items, p => p.Name == "Azúcar Morena 2 lb");
        Assert.Contains((await GetAsync("search=AZÚCAR")).Items, p => p.Name == "Azúcar Blanca 1 lb");
        Assert.Contains((await GetAsync("search=limon")).Items, p => p.Name == "Limón Persa");

        // Cada palabra debe aparecer, en cualquier orden.
        var phrase = await GetAsync("search=entera+leche&pageSize=100");
        Assert.Equal(["Leche Entera 1 L", "Leche Entera 500 ml"], phrase.Items.Select(p => p.Name).Order().ToArray());

        // Los comodines de ILIKE no actúan como tales: "50%" no encuentra "500 gramos".
        Assert.Equal(["Descuento 50% Café"], (await GetAsync("search=50%25")).Items.Select(p => p.Name).ToArray());
        Assert.Empty((await GetAsync("search=a_b")).Items);
    }

    [PostgresFact]
    public async Task GetProducts_ignora_busquedas_de_menos_de_2_caracteres_y_rechaza_las_excesivas()
    {
        await SeedSearchCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        var everything = await GetAsync("pageSize=100");
        foreach (var query in new[] { "search=", "search=%20%20", "search=a" })
        {
            var result = await GetAsync($"{query}&pageSize=100");
            Assert.Equal(everything.TotalCount, result.TotalCount);
        }

        var tooLong = await _client!.GetAsync($"/api/products?search={new string('a', 101)}", ct);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [PostgresFact]
    public async Task GetProducts_con_un_termino_de_1_caracter_dentro_de_una_busqueda_larga_lo_conserva()
    {
        await SeedSearchCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        // "leche 1" exige "leche" Y "1": solo productos de leche con un 1 en el nombre; no es un error.
        var response = await _client!.GetAsync("/api/products?search=leche+1&pageSize=100", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = (await response.Content.ReadFromJsonAsync<PagedResult<PublicProductDto>>(JsonOptions, ct))!;
        Assert.Equal(["Leche Descremada 1 L", "Leche Entera 1 L"], result.Items.Select(p => p.Name).Order().ToArray());
        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Items, p => Assert.Contains("1", p.Name));

        // Es un subconjunto de buscar solo "leche": no devuelve productos que no pidió.
        Assert.True(result.TotalCount < (await GetAsync("search=leche&pageSize=100")).TotalCount);
    }

    [PostgresFact]
    public async Task GetProducts_con_categoria_inexistente_responde_400_y_con_categoria_sin_productos_lista_vacia()
    {
        await SeedSearchCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        var missing = await _client!.GetAsync("/api/products?category=no-existe", ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync(ct));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("category", out _));

        var empty = await GetAsync("category=snacks");
        Assert.Equal(0, empty.TotalCount);
        Assert.Empty(empty.Items);
    }

    [PostgresFact]
    public async Task GetProducts_combina_busqueda_categoria_disponibilidad_orden_y_paginacion()
    {
        await SeedSearchCatalogAsync();

        var all = await GetAsync("search=lb&category=abarrotes&available=true&sort=price&order=desc&pageSize=100");
        Assert.True(all.TotalCount >= 3);
        Assert.All(all.Items, p =>
        {
            Assert.Equal("abarrotes", p.Category.Slug);
            Assert.True(p.Available);
            Assert.Contains("lb", p.Name, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal(all.Items.Select(p => p.Price).OrderDescending(), all.Items.Select(p => p.Price));

        var page2 = await GetAsync("search=lb&category=abarrotes&available=true&sort=price&order=desc&pageSize=2&page=2");
        Assert.Equal(all.TotalCount, page2.TotalCount);
        Assert.Equal(all.Items.Skip(2).Take(2).Select(p => p.Id), page2.Items.Select(p => p.Id));

        // Una combinación sin coincidencias da 200 con totalCount 0, no un error.
        Assert.Equal(0, (await GetAsync("search=leche&category=abarrotes")).TotalCount);
    }

    [PostgresFact]
    public async Task GetProducts_ordena_por_relevancia_con_busqueda_y_respeta_un_orden_explicito()
    {
        await SeedSearchCatalogAsync();

        var byRelevance = (await GetAsync("search=leche&pageSize=100")).Items.Select(p => p.Name).ToList();
        Assert.True(
            byRelevance.IndexOf("Leche Entera 1 L") < byRelevance.IndexOf("Dulce de Leche Condensada"),
            "Un nombre que empieza por la búsqueda y es más corto debe ir antes que uno donde solo la contiene.");

        var explicitRelevance = (await GetAsync("search=leche&sort=relevance&pageSize=100")).Items.Select(p => p.Name);
        Assert.Equal(byRelevance, explicitRelevance);

        // Con sort=name manda el alfabeto: "Dulce de Leche..." antes que "Leche ...".
        var byName = (await GetAsync("search=leche&sort=name&pageSize=100")).Items.Select(p => p.Name).ToList();
        Assert.True(byName.IndexOf("Dulce de Leche Condensada") < byName.IndexOf("Leche Entera 1 L"));
    }

    [PostgresFact]
    public async Task GetProducts_nunca_devuelve_productos_ocultos_con_ningun_filtro()
    {
        var seed = await SeedSearchCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        var queries = new[]
        {
            "pageSize=100",
            "search=baja",
            "search=precio",
            "search=leche&pageSize=100",
            "search=azucar&pageSize=100",
            "category=lacteos&pageSize=100",
            "category=abarrotes&available=true&pageSize=100",
            "available=false&pageSize=100",
            "available=true&pageSize=100",
        };

        foreach (var query in queries)
        {
            var response = await _client!.GetAsync($"/api/products?{query}", ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var raw = await response.Content.ReadAsStringAsync(ct);
            AssertNoSensitiveFields(raw);

            var result = JsonSerializer.Deserialize<PagedResult<PublicProductDto>>(raw, JsonOptions)!;
            Assert.DoesNotContain(result.Items, p => seed.HiddenIds.Contains(p.Id));
        }

        Assert.Empty((await GetAsync("search=baja")).Items);
        Assert.Empty((await GetAsync("search=sospechoso")).Items);
    }

    [PostgresFact]
    public async Task La_busqueda_usa_el_indice_de_trigramas_sin_acentos()
    {
        await SeedSearchCatalogAsync();
        var ct = TestContext.Current.CancellationToken;

        await using var db = _database!.CreateContext();
        await db.Database.OpenConnectionAsync(ct);
        var connection = db.Database.GetDbConnection();

        // Con tablas diminutas el planificador prefiere el recorrido secuencial; se desactiva (solo en esta
        // conexión) para comprobar que la expresión de la consulta coincide con la del índice.
        await using (var set = connection.CreateCommand())
        {
            set.CommandText = "SET enable_seqscan = off";
            await set.ExecuteNonQueryAsync(ct);
        }

        await using var explain = connection.CreateCommand();
        explain.CommandText =
            "EXPLAIN (FORMAT JSON) SELECT id FROM products " +
            @"WHERE public.f_unaccent(display_name) ILIKE public.f_unaccent('%leche%') ESCAPE '\'";
        var plan = Convert.ToString(await explain.ExecuteScalarAsync(ct));

        Assert.Contains("ix_products_display_name_search", plan);
    }

    [PostgresFact]
    public async Task GetCatalogStatus_sin_corridas_exitosas_ignora_intentos_fallidos_o_en_curso_y_marca_desactualizado()
    {
        var ct = TestContext.Current.CancellationToken;

        // 1. Sin ninguna corrida registrada (p. ej. entorno recién sembrado con seed-dev)
        var initialResponse = await _client!.GetAsync("/api/catalog/status", ct);
        Assert.Equal(HttpStatusCode.OK, initialResponse.StatusCode);
        Assert.Equal(true, initialResponse.Headers.CacheControl?.NoStore);

        var initialStatus = (await initialResponse.Content.ReadFromJsonAsync<PublicCatalogStatusDto>(JsonOptions, ct))!;
        Assert.Null(initialStatus.LastSyncedAt);
        Assert.True(initialStatus.IsStale);
        Assert.Equal(CatalogFreshness.DefaultStaleAfterMinutes, initialStatus.StaleAfterMinutes);

        // 2. Corrida fallida y otra en ejecución: ninguna cuenta como sincronización exitosa (US-12)
        var now = DateTime.UtcNow;
        await using (var db = _database!.CreateContext())
        {
            db.SyncRuns.AddRange(
                new SyncRun
                {
                    Id = Guid.NewGuid(),
                    Status = SyncRunStatuses.Failed,
                    Mode = SyncRunModes.Full,
                    StartedAt = now.AddMinutes(-5),
                    FinishedAt = now.AddMinutes(-4),
                    ErrorMessage = "Error simulado de lectura"
                },
                new SyncRun
                {
                    Id = Guid.NewGuid(),
                    Status = SyncRunStatuses.Running,
                    Mode = SyncRunModes.Full,
                    StartedAt = now.AddMinutes(-1),
                    FinishedAt = null
                });
            await db.SaveChangesAsync(ct);
        }

        var afterFailed = await _client.GetFromJsonAsync<PublicCatalogStatusDto>("/api/catalog/status", JsonOptions, ct);
        Assert.NotNull(afterFailed);
        Assert.Null(afterFailed.LastSyncedAt);
        Assert.True(afterFailed.IsStale);
    }

    [PostgresFact]
    public async Task GetCatalogStatus_refleja_ultima_corrida_exitosa_full_o_unchanged_y_evalua_umbral()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTime.UtcNow;
        // Truncamos a microsegundos porque timestamptz en PostgreSQL almacena precisión de microsegundos (10 dígitos tras el segundo = 1 µs = 10 ticks).
        var fullFinishedAt = new DateTime(now.AddMinutes(-35).Ticks / 10 * 10, DateTimeKind.Utc);
        var unchangedFinishedAt = new DateTime(now.AddMinutes(-10).Ticks / 10 * 10, DateTimeKind.Utc);

        await using (var db = _database!.CreateContext())
        {
            db.SyncRuns.Add(new SyncRun
            {
                Id = Guid.NewGuid(),
                Status = SyncRunStatuses.Succeeded,
                Mode = SyncRunModes.Full,
                StartedAt = fullFinishedAt.AddSeconds(-6),
                FinishedAt = fullFinishedAt,
                ProductsRead = 150
            });
            await db.SaveChangesAsync(ct);
        }

        // 1. Corrida completa exitosa dentro de los 45 min por defecto -> vigente
        var afterFull = (await _client!.GetFromJsonAsync<PublicCatalogStatusDto>("/api/catalog/status", JsonOptions, ct))!;
        Assert.Equal(fullFinishedAt, afterFull.LastSyncedAt);
        Assert.False(afterFull.IsStale);

        // 2. Corrida "unchanged" más reciente + intentos posteriores fallido y en curso -> gana la "unchanged" exitosa
        await using (var db = _database.CreateContext())
        {
            db.SyncRuns.AddRange(
                new SyncRun
                {
                    Id = Guid.NewGuid(),
                    Status = SyncRunStatuses.Succeeded,
                    Mode = SyncRunModes.Unchanged,
                    StartedAt = unchangedFinishedAt,
                    FinishedAt = unchangedFinishedAt,
                    ProductsRead = 150
                },
                new SyncRun
                {
                    Id = Guid.NewGuid(),
                    Status = SyncRunStatuses.Failed,
                    Mode = SyncRunModes.Full,
                    StartedAt = now.AddMinutes(-3),
                    FinishedAt = now.AddMinutes(-2),
                    ErrorMessage = "Intento posterior fallido"
                },
                new SyncRun
                {
                    Id = Guid.NewGuid(),
                    Status = SyncRunStatuses.Running,
                    Mode = SyncRunModes.Full,
                    StartedAt = now.AddMinutes(-1),
                    FinishedAt = null
                });
            await db.SaveChangesAsync(ct);
        }

        var afterUnchanged = (await _client!.GetFromJsonAsync<PublicCatalogStatusDto>("/api/catalog/status", JsonOptions, ct))!;
        Assert.Equal(unchangedFinishedAt, afterUnchanged.LastSyncedAt);
        Assert.False(afterUnchanged.IsStale);

        // 3. Con un umbral más estricto (Sync:StaleAfterMinutes = 5), esa misma corrida de hace 10 min queda desactualizada
        await using var strictFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", _database.ConnectionString);
            builder.UseSetting("Sync:StaleAfterMinutes", "5");
        });
        using var strictClient = strictFactory.CreateClient();

        var staleStatus = (await strictClient.GetFromJsonAsync<PublicCatalogStatusDto>("/api/catalog/status", JsonOptions, ct))!;
        Assert.Equal(unchangedFinishedAt, staleStatus.LastSyncedAt);
        Assert.True(staleStatus.IsStale);
        Assert.Equal(5, staleStatus.StaleAfterMinutes);
    }

    private async Task<PagedResult<PublicProductDto>> GetAsync(string query)
    {
        var result = await _client!.GetFromJsonAsync<PagedResult<PublicProductDto>>(
            $"/api/products?{query}", JsonOptions, TestContext.Current.CancellationToken);
        return result!;
    }

    private async Task<SeedIds> SeedSearchCatalogAsync()
    {
        await using var db = _database!.CreateContext();
        var now = DateTime.UtcNow;
        var counter = 0;

        var lacteos = new Category { Id = Guid.NewGuid(), Name = "Lácteos", Slug = "lacteos", Position = 1 };
        var abarrotes = new Category { Id = Guid.NewGuid(), Name = "Abarrotes", Slug = "abarrotes", Position = 2 };
        var snacks = new Category { Id = Guid.NewGuid(), Name = "Snacks", Slug = "snacks", Position = 3 };
        db.Categories.AddRange(lacteos, abarrotes, snacks);

        Product Make(Category category, string name, decimal price, decimal stock, bool active = true) => new()
        {
            Id = Guid.NewGuid(),
            Code = $"COD-SECRETO-{++counter:000}",
            Description = $"DESCR ORIGINAL ASPEL {counter:000}",
            DisplayName = name,
            CategoryId = category.Id,
            PublicPrice = price,
            Stock = stock,
            IsActive = active,
            SyncedAt = now,
        };

        // 7 lácteos visibles (1 agotado).
        db.Products.AddRange(
            Make(lacteos, "Leche Entera 1 L", 45m, 10m),
            Make(lacteos, "Leche Descremada 1 L", 47m, 4m),
            Make(lacteos, "Dulce de Leche Condensada", 30m, 8m),
            Make(lacteos, "Leche Entera 500 ml", 25m, 0m),
            Make(lacteos, "Yogurt Natural", 18m, 6m),
            Make(lacteos, "Queso Fresco", 60m, 3m),
            Make(lacteos, "Crema Ácida", 22m, 2m));

        // 9 abarrotes visibles (1 agotado).
        db.Products.AddRange(
            Make(abarrotes, "Azúcar Morena 2 lb", 35m, 9m),
            Make(abarrotes, "Azúcar Blanca 1 lb", 20m, 0m),
            Make(abarrotes, "Arroz Blanco 2 lb", 32m, 7m),
            Make(abarrotes, "Frijol Rojo 1 lb", 28m, 5m),
            Make(abarrotes, "Aceite Vegetal 1 L", 55m, 12m),
            Make(abarrotes, "Sal Yodada 1 lb", 12m, 20m),
            Make(abarrotes, "Descuento 50% Café", 80m, 3m),
            Make(abarrotes, "Producto 500 gramos", 15m, 3m),
            Make(abarrotes, "Limón Persa", 5m, 40m));

        // Ocultos: coinciden con búsquedas y categorías, pero no deben aparecer nunca.
        var hidden = new[]
        {
            Make(lacteos, "Leche Dada de Baja", 20m, 5m, active: false),
            Make(lacteos, "Leche Sin Precio", 0m, 5m),
            Make(abarrotes, "Azúcar Precio Sospechoso", 100_000m, 5m),
            Make(abarrotes, "   ", 15m, 5m),
        };
        db.Products.AddRange(hidden);

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        return new SeedIds(Guid.Empty, Guid.Empty, Guid.Empty, hidden.Select(p => p.Id).ToArray());
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static void AssertNoSensitiveFields(string rawJson)
    {
        Assert.DoesNotContain("COD-SECRETO", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DESCR ORIGINAL ASPEL", rawJson, StringComparison.OrdinalIgnoreCase);

        using var doc = JsonDocument.Parse(rawJson);
        AssertNoForbiddenKeys(doc.RootElement);
    }

    private static void AssertNoForbiddenKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                Assert.False(
                    prop.Name is "code" or "description" or "stock" or "isActive",
                    $"La respuesta pública expuso el campo interno '{prop.Name}'.");
                AssertNoForbiddenKeys(prop.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                AssertNoForbiddenKeys(item);
            }
        }
    }

    private async Task<SeedIds> SeedCatalogAsync()
    {
        await using var db = _database!.CreateContext();
        var now = DateTime.UtcNow;

        var abarrotes = new Category { Id = Guid.NewGuid(), Name = "Abarrotes", Slug = "abarrotes", Position = 1 };
        var bebidas = new Category { Id = Guid.NewGuid(), Name = "Bebidas", Slug = "bebidas", Position = 2 };
        var lacteos = new Category { Id = Guid.NewGuid(), Name = "Lácteos", Slug = "lacteos", Position = 3 };
        var snacks = new Category { Id = Guid.NewGuid(), Name = "Snacks", Slug = "snacks", Position = 4 };
        db.Categories.AddRange(abarrotes, bebidas, lacteos, snacks);

        var othersId = await db.Categories
            .Where(c => c.Id == Category.OthersId)
            .Select(c => c.Id)
            .SingleAsync(TestContext.Current.CancellationToken);

        var pAgua = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-01",
            Description = "DESCR ORIGINAL ASPEL AGUA 1LT",
            DisplayName = "Agua Pura 1 L",
            CategoryId = bebidas.Id,
            PublicPrice = 18.50m,
            Stock = 12m,
            IsActive = true,
            SyncedAt = now
        };

        var pArroz = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-02",
            Description = "DESCR ORIGINAL ASPEL ARROZ",
            DisplayName = "Arroz Blanco 2 lb",
            CategoryId = abarrotes.Id,
            PublicPrice = 32.10m,
            Stock = 0m,
            IsActive = true,
            SyncedAt = now
        };

        var pLeche = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-03",
            Description = "DESCR ORIGINAL ASPEL LECHE",
            DisplayName = "Leche Entera 1 L",
            CategoryId = lacteos.Id,
            PublicPrice = 45.00m,
            Stock = -3m,
            IsActive = true,
            SyncedAt = now
        };

        var pOtros = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-04",
            Description = "DESCR ORIGINAL ASPEL OTROS",
            DisplayName = "Producto Sin Categoría",
            CategoryId = othersId,
            PublicPrice = 75.25m,
            Stock = 5m,
            IsActive = true,
            SyncedAt = now
        };

        // Ocultos según docs/business-rules.md
        var hiddenInactive = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-H1",
            Description = "DESCR ORIGINAL ASPEL BAJA",
            DisplayName = "Producto Dado de Baja",
            CategoryId = abarrotes.Id,
            PublicPrice = 20m,
            Stock = 5m,
            IsActive = false,
            SyncedAt = now
        };

        var hiddenZeroPrice = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-H2",
            Description = "DESCR ORIGINAL ASPEL SIN PRECIO",
            DisplayName = "Producto Sin Precio",
            CategoryId = abarrotes.Id,
            PublicPrice = 0m,
            Stock = 5m,
            IsActive = true,
            SyncedAt = now
        };

        var hiddenSuspiciousPrice = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-H3",
            Description = "DESCR ORIGINAL ASPEL PRECIO SOSPECHOSO",
            DisplayName = "Producto Precio Sospechoso",
            CategoryId = bebidas.Id,
            PublicPrice = 100_000m,
            Stock = 5m,
            IsActive = true,
            SyncedAt = now
        };

        var hiddenEmptyName = new Product
        {
            Id = Guid.NewGuid(),
            Code = "COD-SECRETO-H4",
            Description = "DESCR ORIGINAL ASPEL SIN NOMBRE",
            DisplayName = "   ",
            CategoryId = lacteos.Id,
            PublicPrice = 15m,
            Stock = 5m,
            IsActive = true,
            SyncedAt = now
        };

        db.Products.AddRange(
            pAgua, pArroz, pLeche, pOtros,
            hiddenInactive, hiddenZeroPrice, hiddenSuspiciousPrice, hiddenEmptyName);

        db.ProductImages.Add(new ProductImage
        {
            Id = Guid.NewGuid(),
            ProductId = pAgua.Id,
            AltText = "Botella de agua pura",
            MimeType = "image/webp",
            FileSizeBytes = 1024,
            ContentSha256 = AguaImageSha256,
            Width = 800,
            Height = 600,
        });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        return new SeedIds(
            pAgua.Id,
            pArroz.Id,
            pLeche.Id,
            [hiddenInactive.Id, hiddenZeroPrice.Id, hiddenSuspiciousPrice.Id, hiddenEmptyName.Id]);
    }

    /// <summary>Versión de la imagen del agua: el catálogo solo lee los metadatos, no hacen falta los bytes.</summary>
    private const string AguaImageSha256 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private sealed record SeedIds(
        Guid VisibleWithImageId,
        Guid VisibleZeroStockId,
        Guid VisibleNegativeStockId,
        Guid[] HiddenIds);
}
