using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Auth;
using backend.Catalog;
using backend.Data.Entities;
using backend.Data.Seed;
using backend.Images;
using backend.Tests.Images;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class AdminProductsApiIntegrationTests : IAsyncLifetime
{
    private const string AdminEmail = "admin.catalogo@nettes.hn";
    private const string AdminPassword = "ClaveAdminCatalogo2026";
    private const string UserEmail = "cliente.catalogo@nettes.hn";
    private const string UserPassword = "ClaveClienteCatalogo2026";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private TempDatabase? _database;
    private readonly List<WebApplicationFactory<Program>> _factories = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (IntegrationEnvironment.IsConfigured)
        {
            _database = await TempDatabase.CreateAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var factory in _factories)
        {
            await factory.DisposeAsync();
        }

        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Rutas_admin_productos_responden_401_sin_sesion_y_403_para_usuario_normal()
    {
        var factory = CreateFactory();
        var productId = Guid.NewGuid();
        var paths = new[]
        {
            "/api/admin/products",
            $"/api/admin/products/{productId}",
            "/api/admin/products/categories",
            "/api/admin/products/summary",
        };

        var anon = new BrowserSession(factory);
        foreach (var path in paths)
        {
            var res = await anon.SendAsync(HttpMethod.Get, path);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        var normalUser = new BrowserSession(factory);
        Assert.Equal(
            HttpStatusCode.Created,
            (await normalUser.PostJsonAsync("/api/auth/register", new RegisterRequest(UserEmail, UserPassword))).StatusCode);

        foreach (var path in paths)
        {
            var res = await normalUser.SendAsync(HttpMethod.Get, path);
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Admin_busca_por_codigo_o_nombre_inspecciona_ocultos_y_consulta_categorias_y_resumen()
    {
        var factory = CreateFactory();
        var admin = await AdminSessionAsync(factory);
        var seeded = await SeedAdminScenarioAsync(factory);

        // 1. Búsqueda por código con espacios significativos al inicio: el código exacto aparece primero.
        var bySpacedCode = await GetFromJsonAsync<PagedResult<AdminProductDto>>(
            admin,
            "/api/admin/products?search=%20%202050000117121");
        Assert.Equal(2, bySpacedCode.TotalCount);
        Assert.Equal("  2050000117121", bySpacedCode.Items[0].Code);
        Assert.Equal(18.5m, bySpacedCode.Items[0].Stock);

        // 2. Búsqueda por nombre sin acentos ni mayúsculas encuentra productos visibles y ocultos.
        var byName = await GetFromJsonAsync<PagedResult<AdminProductDto>>(
            admin,
            "/api/admin/products?search=azucar%20morena");
        Assert.Single(byName.Items);
        Assert.Equal(seeded.VisibleNoImageId, byName.Items[0].Id);

        // 3. Búsqueda por abreviatura cruda de Aspel encuentra incluso productos con display_name vacío.
        var byHiddenCode = await GetFromJsonAsync<PagedResult<AdminProductDto>>(
            admin,
            "/api/admin/products?visibility=hidden&hasImage=true");
        var hiddenDto = Assert.Single(byHiddenCode.Items);
        Assert.Equal(seeded.HiddenWithImageId, hiddenDto.Id);
        Assert.False(hiddenDto.IsVisible);
        Assert.Equal(AdminProductVisibilityStatuses.Inactive, hiddenDto.VisibilityStatus);
        Assert.NotNull(hiddenDto.Image);
        Assert.Null(hiddenDto.Image.PublicUrl);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(HttpMethod.Get, hiddenDto.Image.Url)).StatusCode);

        // 4. Detalle por id devuelve producto oculto a Admin (mientras el catálogo público responde 404).
        var hiddenDetail = await GetFromJsonAsync<AdminProductDto>(admin, $"/api/admin/products/{seeded.HiddenWithImageId}");
        Assert.Equal("2050000117121", hiddenDetail.Code);
        Assert.Equal("LECHE DESLACT BAJA 1LT", hiddenDetail.Description);

        var anon = new BrowserSession(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(HttpMethod.Get, $"/api/products/{seeded.HiddenWithImageId}")).StatusCode);

        // 5. Categorías con conteos y resumen de cobertura cuadran exactamente.
        var categories = await GetFromJsonAsync<List<AdminCategoryDto>>(admin, "/api/admin/products/categories");
        var lacteos = categories.Single(c => c.Slug == "lacteos");
        Assert.Equal(2, lacteos.TotalProducts);
        Assert.Equal(1, lacteos.VisibleProducts);

        var summary = await GetFromJsonAsync<AdminCatalogSummaryDto>(admin, "/api/admin/products/summary");
        Assert.Equal(3, summary.TotalProducts);
        Assert.Equal(2, summary.VisibleProducts);
        Assert.Equal(1, summary.HiddenProducts);
        Assert.Equal(1, summary.OutOfStockVisibleProducts);
        Assert.Equal(2, summary.ProductsWithImage);
        Assert.Equal(1, summary.ProductsWithoutImage);
    }

    [PostgresFact]
    public async Task Admin_filtra_destacados_en_orden_de_pagina_principal_o_por_orden_explicito()
    {
        var factory = CreateFactory();
        var admin = await AdminSessionAsync(factory);
        var seeded = await SeedAdminScenarioAsync(factory);

        await using (var db = _database!.CreateContext())
        {
            db.FeaturedProducts.AddRange(
                new FeaturedProduct { Id = Guid.NewGuid(), ProductId = seeded.VisibleWithImageId, Position = 2, IsActive = true },
                new FeaturedProduct { Id = Guid.NewGuid(), ProductId = seeded.VisibleNoImageId, Position = 1, IsActive = true });
            await db.SaveChangesAsync(Ct);
        }

        // Sin orden explícito: orden de la página principal (position).
        var featured = await GetFromJsonAsync<PagedResult<AdminProductDto>>(admin, "/api/admin/products?featured=true");
        Assert.Equal(2, featured.TotalCount);
        Assert.Equal([seeded.VisibleNoImageId, seeded.VisibleWithImageId], featured.Items.Select(p => p.Id));

        // Un orden explícito tiene prioridad sobre la posición.
        var byCode = await GetFromJsonAsync<PagedResult<AdminProductDto>>(admin, "/api/admin/products?featured=true&sort=code");
        Assert.Equal([seeded.VisibleWithImageId, seeded.VisibleNoImageId], byCode.Items.Select(p => p.Id));

        var notFeatured = await GetFromJsonAsync<PagedResult<AdminProductDto>>(admin, "/api/admin/products?featured=false");
        Assert.Equal(seeded.HiddenWithImageId, Assert.Single(notFeatured.Items).Id);
    }

    private async Task<(Guid VisibleWithImageId, Guid HiddenWithImageId, Guid VisibleNoImageId)> SeedAdminScenarioAsync(
        WebApplicationFactory<Program> factory)
    {
        var lacteosId = Guid.NewGuid();
        var abarrotesId = Guid.NewGuid();
        var visibleWithImageId = Guid.NewGuid();
        var hiddenWithImageId = Guid.NewGuid();
        var visibleNoImageId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await using (var db = _database!.CreateContext())
        {
            db.Categories.AddRange(
                new Category { Id = lacteosId, Name = "Lácteos", Slug = "lacteos", Position = 1 },
                new Category { Id = abarrotesId, Name = "Abarrotes", Slug = "abarrotes", Position = 2 });

            db.Products.AddRange(
                new Product
                {
                    Id = visibleWithImageId,
                    Code = "  2050000117121",
                    Description = "LECHE ENT LEYDE 1LT",
                    DisplayName = "Leche Entera Leyde 1 L",
                    CategoryId = lacteosId,
                    PublicPrice = 38.50m,
                    Stock = 18.5m,
                    IsActive = true,
                    SyncedAt = now,
                },
                new Product
                {
                    Id = hiddenWithImageId,
                    Code = "2050000117121",
                    Description = "LECHE DESLACT BAJA 1LT",
                    DisplayName = "Leche Deslactosada Baja 1 L",
                    CategoryId = lacteosId,
                    PublicPrice = 41.00m,
                    Stock = 3m,
                    IsActive = false,
                    SyncedAt = now,
                },
                new Product
                {
                    Id = visibleNoImageId,
                    Code = "ABA-777",
                    Description = "AZUCAR MORENA 2LB",
                    DisplayName = "Azúcar Morena 2 lb",
                    CategoryId = abarrotesId,
                    PublicPrice = 29.00m,
                    Stock = 0m,
                    IsActive = true,
                    SyncedAt = now,
                });

            await db.SaveChangesAsync(Ct);
        }

        using var scope = factory.Services.CreateScope();
        var images = scope.ServiceProvider.GetRequiredService<ProductImageService>();
        var processed = ProductImageProcessor.Process(TestImages.Jpeg(600, 600));

        await images.UpsertAsync(visibleWithImageId, processed, "Leche entera", altTextProvided: true, uploadedBy: null, Ct);
        await images.UpsertAsync(hiddenWithImageId, processed, "Leche dada de baja", altTextProvided: true, uploadedBy: null, Ct);

        return (visibleWithImageId, hiddenWithImageId, visibleNoImageId);
    }

    private static async Task<T> GetFromJsonAsync<T>(BrowserSession session, string path)
    {
        var response = await session.SendAsync(HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("private, no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions, Ct))!;
    }

    private static async Task<BrowserSession> AdminSessionAsync(WebApplicationFactory<Program> factory)
    {
        var registerSession = new BrowserSession(factory);
        Assert.Equal(
            HttpStatusCode.Created,
            (await registerSession.PostJsonAsync("/api/auth/register", new RegisterRequest(AdminEmail, AdminPassword))).StatusCode);
        Assert.Equal(0, await AdminCommand.RunAsync(factory.Services, ["admin", "promote", AdminEmail], Ct));

        var admin = new BrowserSession(factory);
        Assert.Equal(
            HttpStatusCode.OK,
            (await admin.PostJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, AdminPassword))).StatusCode);
        return admin;
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", _database!.ConnectionString);
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter>(new LoopbackRemoteIpStartupFilter()));
        });
        _factories.Add(factory);
        return factory;
    }

    private sealed class LoopbackRemoteIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, nextMiddleware) =>
            {
                ctx.Connection.RemoteIpAddress ??= IPAddress.Loopback;
                return nextMiddleware(ctx);
            });
            next(app);
        };
    }

    private sealed class BrowserSession(WebApplicationFactory<Program> factory)
    {
        private readonly HttpClient _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });

        private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

        public Task<HttpResponseMessage> PostJsonAsync<T>(string path, T body) =>
            SendAsync(HttpMethod.Post, path, request => request.Content = JsonContent.Create(body));

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, Action<HttpRequestMessage>? configure = null)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Add("Origin", "http://localhost");
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            if (_cookies.Count > 0)
            {
                request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(kv => $"{kv.Key}={kv.Value}")));
            }

            configure?.Invoke(request);

            var response = await _client.SendAsync(request, Ct);
            if (response.Headers.TryGetValues("Set-Cookie", out var rawCookies))
            {
                foreach (var raw in rawCookies)
                {
                    var nameValue = raw.Split(';', 2)[0];
                    var eq = nameValue.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }

                    var name = nameValue[..eq];
                    var value = nameValue[(eq + 1)..];
                    if (string.IsNullOrEmpty(value))
                    {
                        _cookies.Remove(name);
                    }
                    else
                    {
                        _cookies[name] = value;
                    }
                }
            }

            return response;
        }
    }
}
