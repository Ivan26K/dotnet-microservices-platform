using System.Diagnostics;
using Platform.Aggregator.Clients;
using Platform.Aggregator.Models;

namespace Platform.Aggregator.Services;

/// <summary>Лаб. 05 (HTTP REST), лишено для порівняння затримок з gRPC. Aggregator Pattern: замовлення + (паралельно) каталог і відгуки; часткові відмови → Warnings.</summary>
public class HttpOrderAggregator(OrdersClient orders, CatalogClient catalog, ReviewsClient reviews, ILogger<HttpOrderAggregator> logger)
{
    private static readonly ActivitySource Source = new("Platform.Aggregator");

    public async Task<FullOrderDto?> GetFullOrderAsync(long orderId, CancellationToken ct)
    {
        using var activity = Source.StartActivity("AggregateFullOrderHttp");
        activity?.SetTag("order.id", orderId);

        var warnings = new List<string>();
        var order = await orders.GetOrderAsync(orderId, ct);           // без замовлення агрегувати нічого
        if (order is null) return null;

        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var productsTask = SafeAsync(() => catalog.GetProductsAsync(productIds, ct), "catalog-api", warnings);
        var reviewsTask  = SafeAsync(() => reviews.GetForProductsAsync(productIds, ct), "reviews-api", warnings);
        await Task.WhenAll(productsTask, reviewsTask);                // паралельно

        var products = (await productsTask)?.ToDictionary(p => (long)p.Id);
        var reviewsByProduct = await reviewsTask;

        // узгодженість: беремо лише товари й відгуки, що належать позиціям саме цього замовлення
        var lines = order.Items.Select(i => new OrderLine(
            i.ProductId, i.ProductName, i.Quantity, i.UnitPrice,
            products is not null && products.TryGetValue(i.ProductId, out var p)
                ? new CatalogInfo(p.Sku, p.Price, p.AvailableStock, p.CategoryName, p.BrandName) : null,
            reviewsByProduct is not null && reviewsByProduct.TryGetValue(i.ProductId, out var r)
                ? r with { Latest = r.Latest.Where(x => x.ProductId == i.ProductId).ToList() } : null)).ToList();

        if (warnings.Count > 0) activity?.SetTag("aggregation.partial", true);
        logger.LogInformation("Order {OrderId} aggregated: {LinesCount} lines, {WarningsCount} warnings", orderId, lines.Count, warnings.Count);

        return new FullOrderDto(new OrderSummary(order.Id, order.CustomerId, order.Status, order.CreatedAt, order.Total), lines, warnings);
    }

    private async Task<T?> SafeAsync<T>(Func<Task<T>> call, string service, List<string> warnings) where T : class
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await call();
            logger.LogInformation("{Service} responded in {Elapsed} ms", service, sw.ElapsedMilliseconds);
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutException
                                      or Polly.CircuitBreaker.BrokenCircuitException or Polly.Timeout.TimeoutRejectedException)
        {
            logger.LogWarning(ex, "{Service} is unavailable after {Elapsed} ms", service, sw.ElapsedMilliseconds);
            lock (warnings) warnings.Add($"{service} is unavailable");
            return null;
        }
    }
}
