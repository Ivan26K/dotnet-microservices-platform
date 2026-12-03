using Catalog.Bll.Dtos;
using Catalog.Bll.Services;
using Microsoft.Extensions.Hosting.Caching;

namespace Catalog.Api.Caching;

/// <summary>
/// Декоратор IProductService: cache-aside L1 → L2 → БД для картки товару; кожна операція запису синхронно
/// інвалідує ключ catalog:product:{id}. Бізнес-логіка ProductService (Лаб. 03) не змінюється.
/// </summary>
public sealed class CachedProductService(ProductService inner, ITwoLevelCache cache, Catalog.Api.Metrics.CatalogMetrics metrics,
    Microsoft.Extensions.Hosting.Messaging.IEventPublisher events) : IProductService
{
    // Лаб. 07: тривалість кожної операції запису (успішної чи ні) + бізнес-лічильники
    private async Task Measure(string operation, Func<Task> action)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try { await action(); metrics.Duration(operation, "success", sw.Elapsed.TotalMilliseconds); }
        catch (Exception ex) { metrics.Duration(operation, ex.GetType().Name.Replace("Exception", "").ToLowerInvariant(), sw.Elapsed.TotalMilliseconds); throw; }
    }

    public static string ProductKey(int id) => $"catalog:product:{id}";

    public Task<ProductDetailsDto> GetByIdAsync(int id, CancellationToken ct)
        => cache.GetOrCreateAsync<ProductDetailsDto>(ProductKey(id), async c => await inner.GetByIdAsync(id, c), CacheEntrySettings.Default, ct)!;

    // списки з фільтрами змінюються часто й мають багато варіантів ключів — читаємо з БД
    public Task<PagedResult<ProductDto>> GetListAsync(ProductQuery query, CancellationToken ct) => inner.GetListAsync(query, ct);
    public Task<IReadOnlyList<ProductDto>> GetLowStockAsync(int threshold, CancellationToken ct) => inner.GetLowStockAsync(threshold, ct);
    public Task<IReadOnlyList<ProductDto>> GetRecentlyTaggedAsync(string tag, int days, CancellationToken ct) => inner.GetRecentlyTaggedAsync(tag, days, ct);

    public async Task<ProductDto> CreateAsync(CreateProductDto input, CancellationToken ct)
    {
        ProductDto? created = null;
        await Measure("create", async () => { created = await inner.CreateAsync(input, ct); metrics.ProductChanged("create"); });
        return created!;
    }

    public async Task UpdateAsync(int id, UpdateProductDto input, CancellationToken ct)
    => await Measure("update", async () =>
    {
        var before = await inner.GetByIdAsync(id, ct);                     // джерело істини, не кеш
        await inner.UpdateAsync(id, input, ct);                            // спершу збереження в БД…
        metrics.ProductChanged("update");
        await cache.InvalidateAsync(ProductKey(id), "ProductUpdated", ct);
        // …і лише потім публікація (Лаб. 08). Між ними подія може загубитися — гарантію дав би Transactional Outbox.
        if (before.Price != input.Price)
            await events.PublishAsync(new Microsoft.Extensions.Hosting.Messaging.ProductPriceChanged(id, before.Price, input.Price),
                Microsoft.Extensions.Hosting.Messaging.ProductPriceChanged.RoutingKey, ct);
        if (!string.Equals(before.Name, input.Name, StringComparison.Ordinal))
            await events.PublishAsync(new Microsoft.Extensions.Hosting.Messaging.ProductRenamed(id, before.Name, input.Name),
                Microsoft.Extensions.Hosting.Messaging.ProductRenamed.RoutingKey, ct);
    });

    public async Task RemoveStockAsync(int id, int quantity, CancellationToken ct)
    => await Measure("stock_remove", async () => { await inner.RemoveStockAsync(id, quantity, ct); metrics.Stock("remove", quantity); await cache.InvalidateAsync(ProductKey(id), "StockRemoved", ct); });

    public async Task AddStockAsync(int id, int quantity, CancellationToken ct)
    => await Measure("stock_add", async () => { await inner.AddStockAsync(id, quantity, ct); metrics.Stock("add", quantity); await cache.InvalidateAsync(ProductKey(id), "StockAdded", ct); });

    public async Task DeleteAsync(int id, CancellationToken ct)
    => await Measure("delete", async () => { await inner.DeleteAsync(id, ct); metrics.ProductChanged("delete"); await cache.InvalidateAsync(ProductKey(id), "ProductDeleted", ct); });
}

/// <summary>Довідник категорій: рідко змінюється → absolute expiration (L1 5 хв, L2 1 год).</summary>
public sealed class CachedCategoryService(CategoryService inner, ITwoLevelCache cache) : ICategoryService
{
    public const string AllKey = "catalog:categories:all";

    public Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct)
        => cache.GetOrCreateAsync<IReadOnlyList<CategoryDto>>(AllKey, async c => await inner.GetAllAsync(c), CacheEntrySettings.Reference, ct)!;

    public Task<CategoryWithProductsDto> GetWithProductsAsync(int id, CancellationToken ct) => inner.GetWithProductsAsync(id, ct);
}

/// <summary>Прогрівання кешу: довідник категорій і перші товари — під час старту та кожні 10 хв.</summary>
public sealed class CacheWarmupService(IServiceScopeFactory scopes, ILogger<CacheWarmupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(3), ct);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var categories = await scope.ServiceProvider.GetRequiredService<ICategoryService>().GetAllAsync(ct);
                var productsSvc = scope.ServiceProvider.GetRequiredService<IProductService>();
                var page = await productsSvc.GetListAsync(new ProductQuery(), ct);
                foreach (var p in page.Items) await productsSvc.GetByIdAsync(p.Id, ct);
                logger.LogInformation("Cache warmup done: {CategoriesCount} categories, {ProductsCount} products", categories.Count, page.Items.Count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Cache warmup failed");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
