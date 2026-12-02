using backend.Catalog;
using backend.Data.Entities;
using backend.Images;
using Microsoft.EntityFrameworkCore;

namespace backend.Data.Seed;

/// <summary>Resumen de la siembra de productos de prueba para desarrollo local.</summary>
public sealed record DevCatalogSeedReport(int Inserted, int Updated);

/// <summary>
/// Carga un conjunto idempotente de productos de prueba (prefijo DEV-) en PostgreSQL
/// usando las reglas reales de categorización y generación de nombre para mostrar.
/// Solo debe ejecutarse en el entorno Development mientras no esté conectado el agente US-06.
/// </summary>
public sealed class DevCatalogSeeder(
    AppDbContext db,
    CatalogSeeder catalogSeeder,
    CategoryRuleSet ruleSet,
    DisplayDictionary dictionary,
    CatalogProductFields fields,
    ProductImageService images,
    ILogger<DevCatalogSeeder> logger)
{
    private sealed record SampleProduct(
        string Code,
        string Description,
        decimal PublicPrice,
        decimal Stock,
        bool IsActive = true,
        bool HasImage = false);

    private static readonly SampleProduct[] Samples =
    [
        // Productos visibles y disponibles en distintas categorías reales de categories.json
        new("DEV-001", "LECHE ENT LEYDE 1LT", 38.50m, 24m, HasImage: true),
        new("DEV-002", "SOPA MAGGI POLLO FIDEOS 50G", 14.00m, 40m),
        new("DEV-003", "ARROZ BLANCO 2LB", 34.00m, 18.5m),
        new("DEV-004", "BANANO MADURO POR LB", 12.50m, 35m, HasImage: true),
        new("DEV-005", "AGUACATE HASS UNIDAD", 25.00m, 15m, HasImage: true),
        new("DEV-006", "HUEVOS DE GRANJA DOCENA", 62.00m, 12m, HasImage: true),
        new("DEV-007", "PAN BLANCO REBANADO 680G", 54.00m, 9m, HasImage: true),
        new("DEV-008", "JUGO DE NARANJA NATURAL 1LT", 75.00m, 14m, HasImage: true),
        new("DEV-009", "CAFE MOLIDO HONDURENO 500G", 180.00m, 20m, HasImage: true),
        new("DEV-010", "GALLETA CHOKIS CHOCOBASE", 22.00m, 30m),
        new("DEV-011", "SUAVITEL TURQUESA 740ML", 68.00m, 10m),
        new("DEV-012", "LISTERINE FRESHBURST 500ML", 145.00m, 7m),
        new("DEV-013", "PANAL HUGGIES CLASICO JUMBO", 320.00m, 6m),
        new("DEV-014", "ALIMENTO PERRO DOGUI VEGETAL", 95.00m, 11m),
        new("DEV-015", "MARTILLO CARPINTERO 16OZ", 210.00m, 4m),
        new("DEV-016", "CABLE USB UNNO V8", 110.00m, 8m),
        new("DEV-017", "CUADERNO ESPIRAL 100 HOJAS", 42.00m, 22m),
        new("DEV-018", "GLOBO PLATEADO M40", 35.00m, 16m),
        new("DEV-019", "RECARGAS NORMALES CLARO", 50.00m, 99m),
        new("DEV-020", "ARTICULO SIN REGLA CONOCIDA XYZ", 49.99m, 5m), // Cae en "Otros"

        // Productos visibles pero AGOTADOS (Stock <= 0)
        new("DEV-021", "YOGURT FRESA SULITA 100ML", 16.00m, 0m),
        new("DEV-022", "DETERGENTE EN POLVO 1KG", 72.50m, -2m),
        new("DEV-023", "MANZANA ROJA GALA POR LB", 48.00m, 0m, HasImage: true),

        // Productos adicionales para superar el tamaño de página por defecto (24) y probar paginación en frontend
        new("DEV-024", "ACEITE VEGETAL ORISOL 900ML", 64.00m, 19m),
        new("DEV-025", "QUESO SEMISECO POR LB", 115.00m, 8m),
        new("DEV-026", "ZAMBOS PICOSITOS LIMON Y SAL", 18.00m, 45m),
        new("DEV-027", "AGUA OXIGENADA RK 120ML", 28.00m, 14m),
        new("DEV-028", "SARTEN CON ESPATULA 20CM", 295.00m, 5m),
        new("DEV-029", "FOCO LED RECARGABLE VIKINGO", 165.00m, 11m),
        new("DEV-030", "PELOTA DE CUERO INFANTIL", 130.00m, 0m),

        // Productos ocultos según docs/business-rules.md (no deben aparecer en /api/products y responden 404 en detalle)
        new("DEV-H01", "PRODUCTO DADO DE BAJA", 30.00m, 5m, IsActive: false, HasImage: true), // Oculto con imagen: la conserva, pero no se sirve en público
        new("DEV-H02", "PRODUCTO SIN PRECIO EN LISTA", 0m, 5m),
        new("DEV-H03", "PRODUCTO PRECIO SOSPECHOSO", 125_000m, 5m),
        new("DEV-H04", "NULL", 25.00m, 5m), // descripción "NULL": display_name vacío
    ];

    public async Task<DevCatalogSeedReport> SeedAsync(CancellationToken ct = default)
    {
        await catalogSeeder.SeedAsync(ruleSet, dictionary, ct);

        var categoriesBySlug = await db.Categories
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Slug, c => c.Id, StringComparer.Ordinal, ct);

        var devCodes = Samples.Select(s => s.Code).ToArray();
        var existingByCode = await db.Products
            .Where(p => devCodes.Contains(p.Code))
            .ToDictionaryAsync(p => p.Code, StringComparer.Ordinal, ct);

        var now = DateTime.UtcNow;
        int inserted = 0, updated = 0;
        var products = new List<(SampleProduct Sample, Product Product)>(Samples.Length);

        foreach (var sample in Samples)
        {
            var categoryId = fields.GetCategoryId(sample.Description, categoriesBySlug);
            var displayName = fields.GetDisplayName(sample.Description);

            if (!existingByCode.TryGetValue(sample.Code, out var product))
            {
                product = new Product
                {
                    Id = Guid.NewGuid(),
                    Code = sample.Code,
                    Description = sample.Description,
                    DisplayName = displayName,
                    CategoryId = categoryId,
                    PublicPrice = sample.PublicPrice,
                    Stock = sample.Stock,
                    IsActive = sample.IsActive,
                    SyncedAt = now,
                };
                db.Products.Add(product);
                inserted++;
            }
            else
            {
                product.Description = sample.Description;
                product.DisplayName = displayName;
                product.CategoryId = categoryId;
                product.PublicPrice = sample.PublicPrice;
                product.Stock = sample.Stock;
                product.IsActive = sample.IsActive;
                product.SyncedAt = now;
                updated++;
            }

            products.Add((sample, product));
        }

        await db.SaveChangesAsync(ct);

        // Después de guardar los productos (la imagen referencia al producto). Pasan por el mismo procesamiento
        // que las que sube un administrador; son deterministas, así que repetir la siembra no cambia su URL.
        var slugsById = categoriesBySlug.ToDictionary(pair => pair.Value, pair => pair.Key);
        foreach (var (sample, product) in products)
        {
            if (sample.HasImage)
            {
                var image = ProductImageProcessor.Process(DevSampleImages.Create(slugsById[product.CategoryId], sample.Code));
                await images.UpsertAsync(product.Id, image, product.DisplayName, altTextProvided: true, uploadedBy: null, ct);
            }
            else
            {
                await images.DeleteAsync(product.Id, ct);
            }
        }

        var report = new DevCatalogSeedReport(inserted, updated);
        logger.LogInformation("Siembra de datos de prueba (dev): {Report}", report);
        return report;
    }
}
