using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Auth;
using backend.Data.Entities;
using backend.Data.Seed;
using backend.Featured;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class FeaturedProductsApiIntegrationTests : IAsyncLifetime
{
    private const string AdminEmail = "admin.destacados@nettes.hn";
    private const string AdminPassword = "ClaveAdminDestacados2026";
    private const string UserEmail = "cliente.destacados@nettes.hn";
    private const string UserPassword = "ClaveClienteDestacados2026";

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
    public async Task Rutas_admin_destacados_responden_401_y_403_sin_permiso()
    {
        var factory = CreateFactory();
        var id = Guid.NewGuid();

        var anon = new BrowserSession(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.SendAsync(HttpMethod.Get, "/api/admin/featured")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostJsonAsync($"/api/admin/featured/{id}", new AddFeaturedProductRequest())).StatusCode);

        var normalUser = new BrowserSession(factory);
        Assert.Equal(
            HttpStatusCode.Created,
            (await normalUser.PostJsonAsync("/api/auth/register", new RegisterRequest(UserEmail, UserPassword))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await normalUser.SendAsync(HttpMethod.Get, "/api/admin/featured")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await normalUser.PostJsonAsync($"/api/admin/featured/{id}", new AddFeaturedProductRequest())).StatusCode);
    }

    [PostgresFact]
    public async Task Admin_agrega_reordena_desactiva_y_elimina_destacados_sin_exponer_ocultos_ni_inactivos()
    {
        var factory = CreateFactory();
        var admin = await AdminSessionAsync(factory);
        var anon = new BrowserSession(factory);
        var (p1, p2, hiddenId) = await SeedProductsAsync();

        // 1. Agregar dos visibles + uno oculto.
        Assert.Equal(HttpStatusCode.Created, (await admin.PostJsonAsync($"/api/admin/featured/{p1}", new AddFeaturedProductRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostJsonAsync($"/api/admin/featured/{p2}", new AddFeaturedProductRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostJsonAsync($"/api/admin/featured/{hiddenId}", new AddFeaturedProductRequest())).StatusCode);

        // Duplicado responde 409.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostJsonAsync($"/api/admin/featured/{p1}", new AddFeaturedProductRequest())).StatusCode);

        // En público solo aparecen p1 y p2 (nunca el producto oculto) y sin campos privados.
        var publicRaw = await (await anon.SendAsync(HttpMethod.Get, "/api/featured")).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("COD-", publicRaw);
        Assert.DoesNotContain("stock", publicRaw, StringComparison.OrdinalIgnoreCase);

        var publicItems = JsonSerializer.Deserialize<List<PublicFeaturedProductDto>>(publicRaw, JsonOptions)!;
        Assert.Equal([p1, p2], publicItems.Select(x => x.Product.Id).ToArray());

        // 2. Reordenar activos: p2 primero, luego hiddenId, luego p1 -> sin colisiones de índice único.
        var reorderRes = await admin.PutJsonAsync(
            "/api/admin/featured/order",
            new ReorderFeaturedProductsRequest([p2, hiddenId, p1]));
        Assert.Equal(HttpStatusCode.OK, reorderRes.StatusCode);

        var reorderedPublic = await GetJsonAsync<List<PublicFeaturedProductDto>>(anon, "/api/featured");
        Assert.Equal([p2, p1], reorderedPublic.Select(x => x.Product.Id).ToArray());

        // 3. Desactivar p2 -> deja de salir en público y p1 queda en posición 1.
        Assert.Equal(
            HttpStatusCode.OK,
            (await admin.PatchJsonAsync($"/api/admin/featured/{p2}", new UpdateFeaturedProductRequest(IsActive: false))).StatusCode);

        var afterDeactivate = await GetJsonAsync<List<PublicFeaturedProductDto>>(anon, "/api/featured");
        var singlePublic = Assert.Single(afterDeactivate);
        Assert.Equal(p1, singlePublic.Product.Id);
        Assert.Equal(1, singlePublic.Position);

        // 4. Eliminar p1 -> 204.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(HttpMethod.Delete, $"/api/admin/featured/{p1}")).StatusCode);
        Assert.Empty(await GetJsonAsync<List<PublicFeaturedProductDto>>(anon, "/api/featured"));
    }

    private async Task<(Guid P1, Guid P2, Guid Hidden)> SeedProductsAsync()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await using var db = _database!.CreateContext();
        db.Products.AddRange(
            new Product
            {
                Id = p1,
                Code = "COD-DEST-1",
                Description = "CAFE MOLIDO 400G",
                DisplayName = "Café Molido 400 g",
                CategoryId = Category.OthersId,
                PublicPrice = 120m,
                Stock = 10m,
                IsActive = true,
                SyncedAt = now,
            },
            new Product
            {
                Id = p2,
                Code = "COD-DEST-2",
                Description = "PAN MOLDE INTEGRAL",
                DisplayName = "Pan Molde Integral",
                CategoryId = Category.OthersId,
                PublicPrice = 58m,
                Stock = 6m,
                IsActive = true,
                SyncedAt = now,
            },
            new Product
            {
                Id = hidden,
                Code = "COD-DEST-H",
                Description = "PRODUCTO OCULTO",
                DisplayName = "Producto Oculto",
                CategoryId = Category.OthersId,
                PublicPrice = 45m,
                Stock = 4m,
                IsActive = false,
                SyncedAt = now,
            });
        await db.SaveChangesAsync(Ct);

        return (p1, p2, hidden);
    }

    private static async Task<T> GetJsonAsync<T>(BrowserSession session, string path)
    {
        var response = await session.SendAsync(HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions, Ct))!;
    }

    private static async Task<BrowserSession> AdminSessionAsync(WebApplicationFactory<Program> factory)
    {
        var reg = new BrowserSession(factory);
        Assert.Equal(
            HttpStatusCode.Created,
            (await reg.PostJsonAsync("/api/auth/register", new RegisterRequest(AdminEmail, AdminPassword))).StatusCode);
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

        public Task<HttpResponseMessage> PatchJsonAsync<T>(string path, T body) =>
            SendAsync(HttpMethod.Patch, path, request => request.Content = JsonContent.Create(body));

        public Task<HttpResponseMessage> PutJsonAsync<T>(string path, T body) =>
            SendAsync(HttpMethod.Put, path, request => request.Content = JsonContent.Create(body));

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
                    if (eq <= 0) continue;

                    var name = nameValue[..eq];
                    var value = nameValue[(eq + 1)..];
                    if (string.IsNullOrEmpty(value)) _cookies.Remove(name);
                    else _cookies[name] = value;
                }
            }

            return response;
        }
    }
}
