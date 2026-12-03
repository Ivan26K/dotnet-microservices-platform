using Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Catalog.Dal;

/// <summary>
/// Програмний сідінг після MigrateAsync. Довідники (Categories, Brands, Tags) — через HasData з фіксованими Id;
/// тут — товари, ідемпотентно: кожен вставляється, лише якщо такого SKU ще немає.
/// </summary>
public static class DbInitializer
{
    public static async Task SeedAsync(CatalogDbContext db, ILogger logger, CancellationToken ct = default)
    {
        var seed = new (string Sku, string Name, decimal Price, int Cat, int? Brand, int Stock, int[] Tags)[]
        {
            ("NB-001", "Ноутбук Lenovo IdeaPad 5", 32000m, 1, 1, 10, [1]),
            ("NB-002", "Ноутбук Dell XPS 13", 54000m, 1, 3, 4, [1, 3]),
            ("NB-003", "Ноутбук Lenovo Legion 5", 61000m, 1, 1, 2, [3]),
            ("MS-001", "Мишка Logitech M185", 450m, 2, 2, 100, [2]),
            ("MS-002", "Мишка Logitech G502", 2300m, 2, 2, 25, [3]),
            ("KB-001", "Клавіатура Logitech K380", 1200m, 2, 2, 50, []),
            ("KB-002", "Клавіатура Logitech G915", 7800m, 2, 2, 7, [3, 2]),
            ("MN-001", "Монітор Dell P2422H", 8500m, 3, 3, 3, []),
            ("MN-002", "Монітор Dell S2721DGF", 14500m, 3, 3, 6, [3]),
            ("MN-003", "Монітор Lenovo L24i", 5200m, 3, 1, 12, [2]),
            ("HS-001", "Гарнітура Logitech H390", 1100m, 2, 2, 30, [2]),
            ("WC-001", "Вебкамера Logitech C920", 2900m, 2, 2, 15, [1]),
        };

        var existing = await db.Products.Select(p => p.Sku).ToListAsync(ct);
        var added = 0;
        foreach (var s in seed.Where(s => !existing.Contains(s.Sku)))
        {
            var p = new Product(s.Sku, s.Name, s.Price, s.Cat, s.Brand);
            p.AddStock(s.Stock);
            foreach (var tag in s.Tags) p.AddTag(tag);
            if (s.Sku == "NB-001") p.SetDetail("14\", 16 GB RAM, 512 GB SSD", 1400, 24);
            db.Products.Add(p);
            added++;
        }
        if (added > 0) await db.SaveChangesAsync(ct);
        logger.LogInformation("Catalog seed: added {Added} products ({Existing} already existed)", added, existing.Count);
    }
}
