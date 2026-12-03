using backend.Auth;
using backend.Controllers;
using backend.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace backend.Tests.Catalog;

public sealed class AdminProductsControllerUnitTests
{
    [Fact]
    public void Controlador_exige_privilegio_administrativo_AdminAccess()
    {
        var attribute = typeof(AdminProductsController)
            .GetCustomAttributes(typeof(RequireAdminPermissionAttribute), inherit: true)
            .Cast<RequireAdminPermissionAttribute>()
            .SingleOrDefault();

        Assert.NotNull(attribute);
        Assert.Equal(AppPermissions.AdminAccess, attribute.RequiredPermission);
    }

    [Fact]
    public async Task GetProducts_rechaza_parametros_invalidos_antes_de_consultar_base_de_datos()
    {
        var controller = new AdminProductsController(
            db: null!,
            Options.Create(new SyncOptions()),
            TimeProvider.System)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        var result = await controller.GetProducts(
            page: 0,
            pageSize: 101,
            search: new string('x', 105),
            category: null,
            visibility: "invalido",
            hasImage: null,
            available: null,
            sort: "relevance",
            order: "asc",
            ct: TestContext.Current.CancellationToken);

        var objectResult = Assert.IsType<ObjectResult>(result);
        var problem = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        Assert.Equal("private, no-store", controller.Response.Headers.CacheControl.ToString());
        Assert.Contains("page", problem.Errors.Keys);
        Assert.Contains("pageSize", problem.Errors.Keys);
        Assert.Contains("search", problem.Errors.Keys);
        Assert.Contains("visibility", problem.Errors.Keys);
        Assert.Contains("sort", problem.Errors.Keys);
        Assert.Contains("order", problem.Errors.Keys);
    }
}
