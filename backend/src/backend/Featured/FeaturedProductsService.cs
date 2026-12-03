using backend.Catalog;
using backend.Data;
using backend.Data.Entities;
using backend.Images;
using Microsoft.EntityFrameworkCore;

namespace backend.Featured;

public enum FeaturedResultKind
{
    Ok,
    Created,
    NoContent,
    BadRequest,
    NotFound,
    Conflict,
}

public sealed record FeaturedResult(
    FeaturedResultKind Kind,
    object? Body = null,
    string? ProblemType = null,
    string? Title = null,
    string? Detail = null)
{
    public static FeaturedResult Ok(object body) => new(FeaturedResultKind.Ok, body);
    public static FeaturedResult Created(object body) => new(FeaturedResultKind.Created, body);
    public static FeaturedResult NoContent() => new(FeaturedResultKind.NoContent);
    public static FeaturedResult Problem(FeaturedResultKind kind, string type, string title, string detail) =>
        new(kind, null, type, title, detail);
}

public static class FeaturedProblemTypes
{
    public const string ProductNotFound = "featured-product-not-found";
    public const string AlreadyExists = "featured-already-exists";
    public const string NotFeatured = "featured-not-found";
    public const string InvalidOrder = "featured-invalid-order";
}

/// <summary>
/// Gestión de productos destacados y su orden en la página principal (<c>featured_products</c>, US-18).
/// Garantiza que nunca dos destacados activos compartan posición (<c>IX_featured_products_position</c>).
/// </summary>
public sealed class FeaturedProductsService(AppDbContext db)
{
    private const int TempPositionOffset = 1_000_000;

    public async Task<IReadOnlyList<PublicFeaturedProductDto>> ListPublicAsync(CancellationToken ct = default)
    {
        var images = db.ProductImages.AsNoTracking();
        var rows = await (
            from f in db.FeaturedProducts.AsNoTracking()
            join p in db.Products.AsNoTracking().WhereVisible() on f.ProductId equals p.Id
            join img in images on p.Id equals img.ProductId into productImages
            from img in productImages.DefaultIfEmpty()
            where f.IsActive
            orderby f.Position, p.DisplayName
            select new
            {
                f.Position,
                p.Id,
                p.DisplayName,
                p.PublicPrice,
                p.Stock,
                CategorySlug = p.Category.Slug,
                CategoryName = p.Category.Name,
                Sha = img != null ? img.ContentSha256 : null,
                AltText = img != null ? img.AltText : null,
            })
            .ToListAsync(ct);

        return rows.Select(r => new PublicFeaturedProductDto(
            r.Position,
            new PublicProductDto(
                r.Id,
                r.DisplayName,
                Math.Round(r.PublicPrice, 2),
                r.Stock > 0m,
                new PublicCategoryRefDto(r.CategorySlug, r.CategoryName),
                r.Sha is not null ? ProductImageUrls.Build(r.Id, r.Sha) : null,
                r.AltText))).ToList();
    }

    public async Task<IReadOnlyList<AdminFeaturedProductDto>> ListAdminAsync(CancellationToken ct = default)
    {
        var images = db.ProductImages.AsNoTracking();
        var rows = await (
            from f in db.FeaturedProducts.AsNoTracking()
            join p in db.Products.AsNoTracking() on f.ProductId equals p.Id
            join img in images on p.Id equals img.ProductId into productImages
            from img in productImages.DefaultIfEmpty()
            orderby f.IsActive descending, f.Position, p.DisplayName
            select new
            {
                f.ProductId,
                p.Code,
                p.DisplayName,
                p.Description,
                CategorySlug = p.Category.Slug,
                CategoryName = p.Category.Name,
                p.PublicPrice,
                p.Stock,
                p.IsActive,
                ProductImageSha = img != null ? img.ContentSha256 : null,
                f.Position,
                FeaturedActive = f.IsActive,
                f.UpdatedAt,
            })
            .ToListAsync(ct);

        return rows.Select(r => new AdminFeaturedProductDto(
            r.ProductId,
            r.Code,
            r.DisplayName,
            r.Description,
            new PublicCategoryRefDto(r.CategorySlug, r.CategoryName),
            Math.Round(r.PublicPrice, 2),
            r.Stock,
            r.IsActive && r.PublicPrice > 0m && r.PublicPrice < PublicCatalogQueries.MaxPublicPrice && !string.IsNullOrWhiteSpace(r.DisplayName),
            r.ProductImageSha is not null ? ProductImageUrls.BuildAdminContent(r.ProductId, r.ProductImageSha) : null,
            r.Position,
            r.FeaturedActive,
            DateTime.SpecifyKind(r.UpdatedAt, DateTimeKind.Utc))).ToList();
    }

    public async Task<FeaturedResult> AddAsync(Guid productId, AddFeaturedProductRequest request, CancellationToken ct = default)
    {
        if (request.Position is < 1)
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.BadRequest,
                FeaturedProblemTypes.InvalidOrder,
                "Posición inválida",
                "La posición de un producto destacado debe ser mayor o igual a 1.");
        }

        if (!await db.Products.AsNoTracking().AnyAsync(p => p.Id == productId, ct))
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.NotFound,
                FeaturedProblemTypes.ProductNotFound,
                "Producto no encontrado",
                $"No existe un producto registrado con id '{productId}'.");
        }

        if (await db.FeaturedProducts.AsNoTracking().AnyAsync(f => f.ProductId == productId, ct))
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.Conflict,
                FeaturedProblemTypes.AlreadyExists,
                "Producto ya destacado",
                "Este producto ya forma parte de la lista de destacados.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var active = await db.FeaturedProducts
            .Where(f => f.IsActive)
            .OrderBy(f => f.Position)
            .ToListAsync(ct);

        var entity = new FeaturedProduct
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            IsActive = request.IsActive,
            Position = Math.Max(1, active.Count + 1),
        };

        db.FeaturedProducts.Add(entity);

        if (request.IsActive)
        {
            var insertIndex = request.Position.HasValue
                ? Math.Clamp(request.Position.Value - 1, 0, active.Count)
                : active.Count;
            active.Insert(insertIndex, entity);
            await ReindexActivePositionsAsync(active, ct);
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);

        var dto = (await ListAdminAsync(ct)).Single(d => d.ProductId == productId);
        return FeaturedResult.Created(dto);
    }

    public async Task<FeaturedResult> UpdateAsync(Guid productId, UpdateFeaturedProductRequest request, CancellationToken ct = default)
    {
        if (request.Position is < 1)
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.BadRequest,
                FeaturedProblemTypes.InvalidOrder,
                "Posición inválida",
                "La posición de un producto destacado debe ser mayor o igual a 1.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var target = await db.FeaturedProducts.SingleOrDefaultAsync(f => f.ProductId == productId, ct);
        if (target is null)
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.NotFound,
                FeaturedProblemTypes.NotFeatured,
                "Destacado no encontrado",
                "El producto no está en la lista de destacados.");
        }

        var nextActive = request.IsActive ?? target.IsActive;
        var active = await db.FeaturedProducts
            .Where(f => f.IsActive && f.Id != target.Id)
            .OrderBy(f => f.Position)
            .ToListAsync(ct);

        target.IsActive = nextActive;

        if (nextActive)
        {
            var desiredIndex = request.Position.HasValue
                ? Math.Clamp(request.Position.Value - 1, 0, active.Count)
                : Math.Clamp(target.Position - 1, 0, active.Count);
            active.Insert(desiredIndex, target);
            await ReindexActivePositionsAsync(active, ct);
        }
        else
        {
            // Al desactivar se libera su posición y se compactan los activos restantes.
            target.Position = 1;
            await db.SaveChangesAsync(ct);
            await ReindexActivePositionsAsync(active, ct);
        }

        await tx.CommitAsync(ct);

        var dto = (await ListAdminAsync(ct)).Single(d => d.ProductId == productId);
        return FeaturedResult.Ok(dto);
    }

    public async Task<FeaturedResult> ReorderActiveAsync(ReorderFeaturedProductsRequest request, CancellationToken ct = default)
    {
        if (request.ProductIds is null || request.ProductIds.Count == 0)
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.BadRequest,
                FeaturedProblemTypes.InvalidOrder,
                "Lista vacía",
                "Envía la lista ordenada de productos destacados activos.");
        }

        if (request.ProductIds.Distinct().Count() != request.ProductIds.Count)
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.BadRequest,
                FeaturedProblemTypes.InvalidOrder,
                "Productos duplicados",
                "La lista de orden no puede repetir productos.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var active = await db.FeaturedProducts
            .Where(f => f.IsActive)
            .ToListAsync(ct);

        if (active.Count != request.ProductIds.Count ||
            !active.All(f => request.ProductIds.Contains(f.ProductId)))
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.BadRequest,
                FeaturedProblemTypes.InvalidOrder,
                "Lista incompleta",
                "La lista debe incluir exactamente todos los productos destacados activos.");
        }

        var byProduct = active.ToDictionary(f => f.ProductId);
        var ordered = request.ProductIds.Select(id => byProduct[id]).ToList();
        await ReindexActivePositionsAsync(ordered, ct);

        await tx.CommitAsync(ct);
        return FeaturedResult.Ok(await ListAdminAsync(ct));
    }

    public async Task<FeaturedResult> DeleteAsync(Guid productId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var deleted = await db.FeaturedProducts
            .Where(f => f.ProductId == productId)
            .ExecuteDeleteAsync(ct);

        if (deleted == 0)
        {
            return FeaturedResult.Problem(
                FeaturedResultKind.NotFound,
                FeaturedProblemTypes.NotFeatured,
                "Destacado no encontrado",
                "El producto no está en la lista de destacados.");
        }

        var remainingActive = await db.FeaturedProducts
            .Where(f => f.IsActive)
            .OrderBy(f => f.Position)
            .ToListAsync(ct);
        await ReindexActivePositionsAsync(remainingActive, ct);

        await tx.CommitAsync(ct);
        return FeaturedResult.NoContent();
    }

    /// <summary>
    /// Reasigna posiciones consecutivas <c>1..N</c> en dos pasos dentro de la transacción para evitar
    /// colisiones temporales con el índice único parcial <c>(position) WHERE is_active</c>.
    /// </summary>
    private async Task ReindexActivePositionsAsync(IReadOnlyList<FeaturedProduct> orderedActive, CancellationToken ct)
    {
        if (orderedActive.Count == 0)
        {
            return;
        }

        // Paso 1: mover las filas existentes a un rango temporal libre.
        for (var i = 0; i < orderedActive.Count; i++)
        {
            orderedActive[i].Position = TempPositionOffset + i + 1;
        }
        await db.SaveChangesAsync(ct);

        // Paso 2: asignar las posiciones finales 1..N.
        for (var i = 0; i < orderedActive.Count; i++)
        {
            orderedActive[i].Position = i + 1;
        }
        await db.SaveChangesAsync(ct);
    }
}
