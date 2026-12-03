using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Auth;
using backend.Content;
using backend.Data.Entities;
using backend.Data.Seed;
using backend.Tests.Images;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class SiteContentApiIntegrationTests : IAsyncLifetime
{
    private const string AdminEmail = "admin.contenido@nettes.hn";
    private const string AdminPassword = "ClaveAdminContenido2026";
    private const string UserEmail = "cliente.contenido@nettes.hn";
    private const string UserPassword = "ClaveClienteContenido2026";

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
    public async Task Rutas_admin_site_content_exigen_sesion_y_rol_admin()
    {
        var factory = CreateFactory();
        var anon = new BrowserSession(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.SendAsync(HttpMethod.Get, "/api/admin/site-content")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostBannerAsync("Promo", TestImages.Jpeg(1600, 600))).StatusCode);

        var normalUser = new BrowserSession(factory);
        Assert.Equal(
            HttpStatusCode.Created,
            (await normalUser.PostJsonAsync("/api/auth/register", new RegisterRequest(UserEmail, UserPassword))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await normalUser.SendAsync(HttpMethod.Get, "/api/admin/site-content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await normalUser.PostBannerAsync("Promo", TestImages.Jpeg(1600, 600))).StatusCode);
    }

    [PostgresFact]
    public async Task Ciclo_completo_creacion_edicion_vigencia_desactivacion_y_publicacion()
    {
        var factory = CreateFactory();
        var admin = await AdminSessionAsync(factory);
        var anon = new BrowserSession(factory);
        var now = DateTime.UtcNow;

        // 1. Banner activo sin límite de fechas -> 201 y aparece en /api/site-content junto con su imagen WebP.
        var createdRes = await admin.PostBannerAsync(
            "Semana fresca",
            TestImages.Jpeg(2000, 750),
            body: "Frutas y verduras",
            ctaText: "Ver ofertas",
            isActive: true,
            displayOrder: 1);
        Assert.Equal(HttpStatusCode.Created, createdRes.StatusCode);
        var banner = (await createdRes.Content.ReadFromJsonAsync<AdminSiteContentDto>(JsonOptions, Ct))!;
        Assert.True(banner.IsCurrentlyPublished);
        Assert.Equal(1600, banner.Width);
        Assert.NotNull(banner.PublicImageUrl);

        var published = await GetJsonAsync<List<PublicSiteContentDto>>(anon, "/api/site-content?type=banner");
        Assert.Single(published);
        Assert.Equal(banner.Id, published[0].Id);
        Assert.Equal(HttpStatusCode.OK, (await anon.SendAsync(HttpMethod.Get, banner.PublicImageUrl!)).StatusCode);

        // 2. Desactivar -> desaparece del catálogo público y la URL pública responde 404, pero Admin sigue viéndolo.
        var deactivateRes = await admin.PatchJsonAsync(
            $"/api/admin/site-content/{banner.Id}",
            new UpdateSiteContentRequest(null, null, null, null, IsActive: false, null, null, null));
        Assert.Equal(HttpStatusCode.OK, deactivateRes.StatusCode);

        Assert.Empty(await GetJsonAsync<List<PublicSiteContentDto>>(anon, "/api/site-content"));
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(HttpMethod.Get, banner.PublicImageUrl!)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(HttpMethod.Get, banner.ImageUrl!)).StatusCode);

        // 3. Fechas inválidas (fin anterior a inicio) -> 400 ValidationProblemDetails.
        var badDatesRes = await admin.PostBannerAsync(
            "Fechas malas",
            TestImages.Png(800, 400),
            startAt: now.AddDays(2),
            endAt: now.AddDays(1));
        Assert.Equal(HttpStatusCode.BadRequest, badDatesRes.StatusCode);

        // 4. Promoción programada a futuro -> no se publica hasta su fecha de inicio.
        var futureRes = await admin.PostBannerAsync(
            "Navidad futura",
            bytes: null,
            contentType: SiteContentTypes.Promotion,
            isActive: true,
            startAt: now.AddDays(3),
            endAt: now.AddDays(10));
        Assert.Equal(HttpStatusCode.Created, futureRes.StatusCode);
        Assert.Empty(await GetJsonAsync<List<PublicSiteContentDto>>(anon, "/api/site-content"));

        // 5. Eliminar -> 204 y desaparece de administración.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(HttpMethod.Delete, $"/api/admin/site-content/{banner.Id}")).StatusCode);
        var remaining = await GetJsonAsync<List<AdminSiteContentDto>>(admin, "/api/admin/site-content");
        Assert.Single(remaining);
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
                services.AddSingleton<IStartupFilter>(new LoopbackStartupFilter()));
        });
        _factories.Add(factory);
        return factory;
    }

    private sealed class LoopbackStartupFilter : IStartupFilter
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

        public Task<HttpResponseMessage> PostBannerAsync(
            string title,
            byte[]? bytes,
            string contentType = SiteContentTypes.Banner,
            string? body = null,
            string? ctaText = null,
            bool isActive = true,
            int displayOrder = 1,
            DateTime? startAt = null,
            DateTime? endAt = null) =>
            SendAsync(HttpMethod.Post, "/api/admin/site-content", request =>
            {
                var form = new MultipartFormDataContent
                {
                    { new StringContent(contentType), "contentType" },
                    { new StringContent(title), "title" },
                    { new StringContent(isActive ? "true" : "false"), "isActive" },
                    { new StringContent(displayOrder.ToString()), "displayOrder" },
                };
                if (body is not null) form.Add(new StringContent(body), "body");
                if (ctaText is not null) form.Add(new StringContent(ctaText), "ctaText");
                if (startAt.HasValue) form.Add(new StringContent(startAt.Value.ToString("O")), "startAt");
                if (endAt.HasValue) form.Add(new StringContent(endAt.Value.ToString("O")), "endAt");
                if (bytes is not null)
                {
                    var file = new ByteArrayContent(bytes);
                    file.Headers.ContentType = MediaTypeHeaderValue.Parse("application/octet-stream");
                    form.Add(file, "file", "banner.jpg");
                }

                request.Content = form;
            });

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
