using backend.Auth;
using backend.Controllers;
using backend.Featured;

namespace backend.Tests.Featured;

public sealed class FeaturedProductsUnitTests
{
    [Fact]
    public void Controlador_admin_exige_privilegio_FeaturedProductsManage()
    {
        var attribute = typeof(AdminFeaturedController)
            .GetCustomAttributes(typeof(RequireAdminPermissionAttribute), inherit: true)
            .Cast<RequireAdminPermissionAttribute>()
            .SingleOrDefault();

        Assert.NotNull(attribute);
        Assert.Equal(AppPermissions.FeaturedProductsManage, attribute.RequiredPermission);
    }

    [Fact]
    public async Task AddAsync_y_UpdateAsync_rechazan_posicion_menor_a_uno_antes_de_tocar_db()
    {
        var service = new FeaturedProductsService(db: null!);
        var ct = TestContext.Current.CancellationToken;

        var addResult = await service.AddAsync(Guid.NewGuid(), new AddFeaturedProductRequest(Position: 0), ct);
        Assert.Equal(FeaturedResultKind.BadRequest, addResult.Kind);
        Assert.Equal(FeaturedProblemTypes.InvalidOrder, addResult.ProblemType);

        var updateResult = await service.UpdateAsync(Guid.NewGuid(), new UpdateFeaturedProductRequest(Position: 0), ct);
        Assert.Equal(FeaturedResultKind.BadRequest, updateResult.Kind);
        Assert.Equal(FeaturedProblemTypes.InvalidOrder, updateResult.ProblemType);
    }

    [Fact]
    public async Task ReorderActiveAsync_rechaza_listas_vacias_o_con_duplicados()
    {
        var service = new FeaturedProductsService(db: null!);
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();

        var emptyResult = await service.ReorderActiveAsync(new ReorderFeaturedProductsRequest([]), ct);
        Assert.Equal(FeaturedResultKind.BadRequest, emptyResult.Kind);
        Assert.Equal(FeaturedProblemTypes.InvalidOrder, emptyResult.ProblemType);

        var duplicateResult = await service.ReorderActiveAsync(new ReorderFeaturedProductsRequest([id, id]), ct);
        Assert.Equal(FeaturedResultKind.BadRequest, duplicateResult.Kind);
        Assert.Equal(FeaturedProblemTypes.InvalidOrder, duplicateResult.ProblemType);
    }
}
