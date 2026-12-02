using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Auth;
using backend.Catalog;
using backend.Data.Entities;
using backend.Favorites;
using backend.Images;
using backend.Tests.Images;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Integration;

/// <summary>Imágenes de productos (US-16): administración, URL pública, catálogo y favoritos, contra PostgreSQL real.</summary>
[Trait("Category", "Integration")]
public sealed class ProductImagesApiIntegrationTests : IAsyncLifetime
{
    private const string AdminEmail = "encargado.imagenes@nettes.hn";
    private const string AdminPassword = "ClaveImagenes2026";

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
    public async Task Subir_reemplazar_cambiar_texto_y_quitar_se_refleja_en_catalogo_y_favoritos()
    {
        var factory = CreateFactory();
        var productId = await SeedProductAsync("IMG-001", visible: true);
        var admin = await AdminSessionAsync(factory);

        // El administrador también guarda el producto en favoritos, para comprobar la URL que devuelve /api/favorites.
        Assert.Equal(HttpStatusCode.Created, (await admin.SendAsync(HttpMethod.Post, $"/api/favorites/{productId}")).StatusCode);

        // 1. Crear con JPEG: 201.
        var created = await admin.PutImageAsync(productId, TestImages.Jpeg(1600, 1200), "foto.jpg", altText: "Leche en botella");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var first = await created.Content.ReadFromJsonAsync<AdminProductImageDto>(Ct);
        Assert.NotNull(first);
        Assert.Equal("image/webp", first.MimeType);
        Assert.Equal(800, first.Width);
        Assert.Equal(600, first.Height);
        Assert.Equal("Leche en botella", first.AltText);
        Assert.StartsWith($"/api/products/{productId}/image/", first.ImageUrl);

        // La URL pública: bytes WebP, caché inmutable, ETag, nosniff y 304 con If-None-Match.
        var anon = new BrowserSession(factory);
        var served = await anon.SendAsync(HttpMethod.Get, first.ImageUrl);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/webp", served.Content.Headers.ContentType?.MediaType);
        Assert.Equal("public, max-age=31536000, immutable", served.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", served.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("sandbox", served.Headers.GetValues("Content-Security-Policy").Single());
        var etag = served.Headers.ETag;
        Assert.NotNull(etag);
        Assert.True(TestImages.IsWebp(await served.Content.ReadAsByteArrayAsync(Ct)));

        var revalidated = await anon.SendAsync(HttpMethod.Get, first.ImageUrl, request => request.Headers.IfNoneMatch.Add(etag));
        Assert.Equal(HttpStatusCode.NotModified, revalidated.StatusCode);

        // El catálogo (listado y detalle) y favoritos devuelven la URL y el texto alternativo.
        var detail = await GetPublicProductAsync(anon, productId);
        Assert.Equal(first.ImageUrl, detail.ImageUrl);
        Assert.Equal("Leche en botella", detail.ImageAlt);
        Assert.Equal(first.ImageUrl, (await ListPublicProductAsync(anon, productId)).ImageUrl);
        Assert.Equal(first.ImageUrl, (await GetFavoriteAsync(admin, productId)).ImageUrl);

        // 2. Reemplazar con PNG sin texto alternativo: 200, cambia la URL, se conserva el texto y la URL vieja ya no sirve.
        var replaced = await admin.PutImageAsync(productId, TestImages.Png(500, 500), "otra.png");
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        var second = await replaced.Content.ReadFromJsonAsync<AdminProductImageDto>(Ct);
        Assert.NotNull(second);
        Assert.NotEqual(first.ImageUrl, second.ImageUrl);
        Assert.Equal("Leche en botella", second.AltText);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(HttpMethod.Get, first.ImageUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.SendAsync(HttpMethod.Get, second.ImageUrl)).StatusCode);
        Assert.Equal(second.ImageUrl, (await GetPublicProductAsync(anon, productId)).ImageUrl);
        Assert.Equal(second.ImageUrl, (await GetFavoriteAsync(admin, productId)).ImageUrl);

        // 3. Reemplazar con WebP.
        var webp = await admin.PutImageAsync(productId, TestImages.Webp(), "foto.webp", altText: "");
        Assert.Equal(HttpStatusCode.OK, webp.StatusCode);
        var third = await webp.Content.ReadFromJsonAsync<AdminProductImageDto>(Ct);
        Assert.NotNull(third);
        Assert.Null(third.AltText); // un texto vacío lo quita

        // 4. Cambiar solo el texto alternativo.
        var patched = await admin.SendAsync(HttpMethod.Patch, $"/api/admin/products/{productId}/image",
            request => request.Content = JsonContent.Create(new UpdateProductImageAltRequest("  Botella de 1 L  ")));
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        Assert.Equal("Botella de 1 L", (await GetPublicProductAsync(anon, productId)).ImageAlt);
        Assert.Equal(third.ImageUrl, (await GetPublicProductAsync(anon, productId)).ImageUrl);

        // 5. Quitar: 204, el catálogo vuelve a la imagen genérica y repetir también da 204.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(HttpMethod.Delete, $"/api/admin/products/{productId}/image")).StatusCode);
        Assert.Null((await GetPublicProductAsync(anon, productId)).ImageUrl);
        Assert.Null((await GetFavoriteAsync(admin, productId)).ImageUrl);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(HttpMethod.Get, third.ImageUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(HttpMethod.Delete, $"/api/admin/products/{productId}/image")).StatusCode);

        await using var db = _database!.CreateContext();
        Assert.Equal(0, await db.ProductImages.CountAsync(Ct));
        Assert.Equal(0, await db.ProductImageContents.CountAsync(Ct));
    }

    [PostgresFact]
    public async Task Rechaza_archivos_no_validos_y_conserva_la_imagen_anterior()
    {
        var factory = CreateFactory();
        var productId = await SeedProductAsync("IMG-002", visible: true);
        var admin = await AdminSessionAsync(factory);

        var original = await (await admin.PutImageAsync(productId, TestImages.Jpeg(), "original.jpg"))
            .Content.ReadFromJsonAsync<AdminProductImageDto>(Ct);
        Assert.NotNull(original);

        await AssertProblemAsync(await admin.PutImageAsync(productId, TestImages.Svg(), "logo.svg", "image/svg+xml"),
            HttpStatusCode.BadRequest, ProductImageProblemTypes.UnsupportedFormat);
        await AssertProblemAsync(await admin.PutImageAsync(productId, TestImages.Text(), "foto.jpg", "image/jpeg"),
            HttpStatusCode.BadRequest, ProductImageProblemTypes.UnsupportedFormat);
        await AssertProblemAsync(await admin.PutImageAsync(productId, TestImages.Truncate(TestImages.Jpeg(800, 600)), "cortada.jpg"),
            HttpStatusCode.BadRequest, ProductImageProblemTypes.Corrupt);
        await AssertProblemAsync(await admin.PutImageAsync(productId, TestImages.PngHeaderOnly(20_000, 20_000), "bomba.png"),
            HttpStatusCode.BadRequest, ProductImageProblemTypes.TooManyPixels);
        await AssertProblemAsync(await admin.PutImageAsync(productId, new byte[ProductImageProcessor.MaxUploadBytes + 1], "enorme.jpg"),
            HttpStatusCode.RequestEntityTooLarge, ProductImageProblemTypes.TooLarge);

        // Un formulario cortado a la mitad (como el que deja pasar un proxy que trunca el cuerpo).
        await AssertProblemAsync(await admin.PutTruncatedFormAsync(productId, TestImages.Jpeg(800, 600)),
            HttpStatusCode.BadRequest, ProductImageProblemTypes.Corrupt);

        // Sin el campo "file".
        await AssertProblemAsync(
            await admin.SendAsync(HttpMethod.Put, $"/api/admin/products/{productId}/image",
                request => request.Content = new MultipartFormDataContent { { new StringContent("solo texto"), "altText" } }),
            HttpStatusCode.BadRequest, ProductImageProblemTypes.Missing);

        // Texto alternativo demasiado largo.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PutImageAsync(productId, TestImages.Jpeg(), "foto.jpg", altText: new string('a', 256))).StatusCode);

        // Producto inexistente.
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutImageAsync(Guid.NewGuid(), TestImages.Jpeg(), "foto.jpg")).StatusCode);

        // Nada de lo anterior tocó la imagen original.
        var current = await (await admin.SendAsync(HttpMethod.Get, $"/api/admin/products/{productId}/image"))
            .Content.ReadFromJsonAsync<AdminProductImageDto>(Ct);
        Assert.NotNull(current);
        Assert.Equal(original.ImageUrl, current.ImageUrl);
    }

    [PostgresFact]
    public async Task Sin_sesion_401_usuario_normal_403_y_otro_origen_403()
    {
        var factory = CreateFactory();
        var productId = await SeedProductAsync("IMG-003", visible: true);
        var path = $"/api/admin/products/{productId}/image";

        var anon = new BrowserSession(factory);
        await AssertProblemAsync(await anon.PutImageAsync(productId, TestImages.Jpeg(), "foto.jpg"),
            HttpStatusCode.Unauthorized, AuthProblemTypes.Unauthenticated);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.SendAsync(HttpMethod.Get, $"{path}/content")).StatusCode);

        var user = new BrowserSession(factory);
        Assert.Equal(HttpStatusCode.Created,
            (await user.PostJsonAsync("/api/auth/register", new RegisterRequest("cliente.imagenes@nettes.hn", "ClaveCliente2026"))).StatusCode);
        await AssertProblemAsync(await user.PutImageAsync(productId, TestImages.Jpeg(), "foto.jpg"),
            HttpStatusCode.Forbidden, AuthProblemTypes.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.SendAsync(HttpMethod.Delete, path)).StatusCode);

        // Un administrador con sesión, pero la solicitud viene de otro sitio (CSRF): se rechaza antes de tocar nada.
        var admin = await AdminSessionAsync(factory);
        await AssertProblemAsync(
            await admin.PutImageAsync(productId, TestImages.Jpeg(), "foto.jpg", configure: request =>
            {
                request.Headers.Remove("Sec-Fetch-Site");
                request.Headers.Add("Sec-Fetch-Site", "cross-site");
            }),
            HttpStatusCode.Forbidden, AuthProblemTypes.CsrfRejected);
        await AssertProblemAsync(
            await admin.SendAsync(HttpMethod.Delete, path, request =>
            {
                request.Headers.Remove("Sec-Fetch-Site");
                request.Headers.Remove("Origin");
                request.Headers.Add("Origin", "https://sitio-malicioso.example");
            }),
            HttpStatusCode.Forbidden, AuthProblemTypes.CsrfRejected);

        await using var db = _database!.CreateContext();
        Assert.Equal(0, await db.ProductImages.CountAsync(Ct));
    }

    [PostgresFact]
    public async Task Producto_oculto_conserva_su_imagen_pero_no_la_expone_en_publico()
    {
        var factory = CreateFactory();
        var productId = await SeedProductAsync("IMG-004", visible: true);
        var admin = await AdminSessionAsync(factory);
        Assert.Equal(HttpStatusCode.Created, (await admin.SendAsync(HttpMethod.Post, $"/api/favorites/{productId}")).StatusCode);

        var image = await (await admin.PutImageAsync(productId, TestImages.Png(), "foto.png", altText: "Producto"))
            .Content.ReadFromJsonAsync<AdminProductImageDto>(Ct);
        Assert.NotNull(image);

        // La sincronización lo da de baja (STATUS = 'B'): nunca borra productos ni imágenes.
        await using (var db = _database!.CreateContext())
        {
            await db.Products.Where(p => p.Id == productId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, false), Ct);
        }

        var anon = new BrowserSession(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(HttpMethod.Get, $"/api/products/{productId}")).StatusCode);
        var list = await (await anon.SendAsync(HttpMethod.Get, "/api/products?pageSize=100"))
            .Content.ReadFromJsonAsync<PagedResult<PublicProductDto>>(Ct);
        Assert.NotNull(list);
        Assert.DoesNotContain(list.Items, p => p.Id == productId);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.SendAsync(HttpMethod.Get, image.ImageUrl)).StatusCode);

        var favorite = await GetFavoriteAsync(admin, productId);
        Assert.False(favorite.IsVisible);
        Assert.Null(favorite.ImageUrl);
        Assert.Null(favorite.ImageAlt);

        // La administración sí la ve, y la fila sigue en la base.
        var adminContent = await admin.SendAsync(HttpMethod.Get, $"/api/admin/products/{productId}/image/content");
        Assert.Equal(HttpStatusCode.OK, adminContent.StatusCode);
        Assert.True(adminContent.Headers.CacheControl is { Private: true, NoStore: true },
            $"Cache-Control: {adminContent.Headers.CacheControl}");
        Assert.True(TestImages.IsWebp(await adminContent.Content.ReadAsByteArrayAsync(Ct)));

        // Un producto oculto también acepta imagen (para dejarla lista antes de que aparezca).
        Assert.Equal(HttpStatusCode.OK, (await admin.PutImageAsync(productId, TestImages.Jpeg(), "nueva.jpg")).StatusCode);

        // Al volver a estar activo, la imagen reaparece sin hacer nada más.
        await using (var db = _database!.CreateContext())
        {
            await db.Products.Where(p => p.Id == productId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, true), Ct);
            Assert.Equal(1, await db.ProductImages.CountAsync(i => i.ProductId == productId, Ct));
        }

        Assert.NotNull((await GetPublicProductAsync(anon, productId)).ImageUrl);
    }

    [PostgresFact]
    public async Task La_imagen_servida_no_conserva_exif_ni_gps()
    {
        var factory = CreateFactory();
        var productId = await SeedProductAsync("IMG-005", visible: true);
        var admin = await AdminSessionAsync(factory);

        var input = TestImages.JpegWithExif(orientation: 6, width: 200, height: 100);
        Assert.True(TestImages.Contains(input, TestImages.GpsMarker));

        var image = await (await admin.PutImageAsync(productId, input, "IMG_0001.jpg"))
            .Content.ReadFromJsonAsync<AdminProductImageDto>(Ct);
        Assert.NotNull(image);
        Assert.Equal(100, image.Width); // se aplicó la orientación
        Assert.Equal(200, image.Height);

        var bytes = await (await new BrowserSession(factory).SendAsync(HttpMethod.Get, image.ImageUrl)).Content.ReadAsByteArrayAsync(Ct);
        Assert.True(TestImages.IsWebp(bytes));
        Assert.False(TestImages.Contains(bytes, "Exif"));
        Assert.False(TestImages.Contains(bytes, TestImages.GpsMarker));
        Assert.False(TestImages.Contains(bytes, "IMG_0001")); // el nombre del archivo del usuario no se guarda
    }

    private async Task<Guid> SeedProductAsync(string code, bool visible)
    {
        var id = Guid.NewGuid();
        await using var db = _database!.CreateContext();
        db.Products.Add(new Product
        {
            Id = id,
            Code = code,
            Description = "LECHE ENT 1LT",
            DisplayName = "Leche Entera 1 L",
            CategoryId = Category.OthersId,
            PublicPrice = 36.50m,
            Stock = 8m,
            IsActive = visible,
            SyncedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);
        return id;
    }

    private static async Task<BrowserSession> AdminSessionAsync(WebApplicationFactory<Program> factory)
    {
        var session = new BrowserSession(factory);
        var registered = await session.PostJsonAsync("/api/auth/register", new RegisterRequest(AdminEmail, AdminPassword));
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        Assert.Equal(0, await AdminCommand.RunAsync(factory.Services, ["admin", "promote", AdminEmail], Ct));

        var admin = new BrowserSession(factory);
        Assert.Equal(HttpStatusCode.OK,
            (await admin.PostJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, AdminPassword))).StatusCode);
        return admin;
    }

    private static async Task<PublicProductDto> GetPublicProductAsync(BrowserSession session, Guid productId)
    {
        var response = await session.SendAsync(HttpMethod.Get, $"/api/products/{productId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PublicProductDto>(Ct))!;
    }

    private static async Task<PublicProductDto> ListPublicProductAsync(BrowserSession session, Guid productId)
    {
        var list = await (await session.SendAsync(HttpMethod.Get, "/api/products?pageSize=100"))
            .Content.ReadFromJsonAsync<PagedResult<PublicProductDto>>(Ct);
        Assert.NotNull(list);
        return list.Items.Single(p => p.Id == productId);
    }

    private static async Task<FavoriteItemDto> GetFavoriteAsync(BrowserSession session, Guid productId)
    {
        var items = await (await session.SendAsync(HttpMethod.Get, "/api/favorites"))
            .Content.ReadFromJsonAsync<List<FavoriteItemDto>>(Ct);
        Assert.NotNull(items);
        return items.Single(f => f.ProductId == productId);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(status == response.StatusCode, $"Se esperaba {(int)status} y llegó {(int)response.StatusCode}: {body}");
        var problem = JsonSerializer.Deserialize<ProblemDetails>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(problem);
        Assert.True(type == problem.Type, $"Se esperaba el tipo '{type}' y llegó: {body}");
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", _database!.ConnectionString);
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter>(new SimulatedPrivateProxyStartupFilter()));
        });
        _factories.Add(factory);
        return factory;
    }

    private sealed class SimulatedPrivateProxyStartupFilter : IStartupFilter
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

    /// <summary>Navegador simulado: guarda las cookies y envía los encabezados de mismo origen que valida el filtro CSRF.</summary>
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

        public Task<HttpResponseMessage> PutImageAsync(
            Guid productId,
            byte[] bytes,
            string fileName,
            string contentType = "application/octet-stream",
            string? altText = null,
            Action<HttpRequestMessage>? configure = null) =>
            SendAsync(HttpMethod.Put, $"/api/admin/products/{productId}/image", request =>
            {
                request.Content = BuildForm(bytes, fileName, contentType, altText);
                configure?.Invoke(request);
            });

        /// <summary>Envía la primera mitad de un formulario válido, sin el cierre del multipart.</summary>
        public async Task<HttpResponseMessage> PutTruncatedFormAsync(Guid productId, byte[] bytes)
        {
            using var form = BuildForm(bytes, "foto.jpg", "image/jpeg", altText: null);
            var full = await form.ReadAsByteArrayAsync(Ct);
            var contentType = form.Headers.ContentType!;

            return await SendAsync(HttpMethod.Put, $"/api/admin/products/{productId}/image", request =>
            {
                request.Content = new ByteArrayContent(full[..(full.Length / 2)]);
                request.Content.Headers.ContentType = contentType;
            });
        }

        private static MultipartFormDataContent BuildForm(byte[] bytes, string fileName, string contentType, string? altText)
        {
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
            var form = new MultipartFormDataContent { { file, "file", fileName } };
            if (altText is not null)
            {
                form.Add(new StringContent(altText), "altText");
            }

            return form;
        }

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
