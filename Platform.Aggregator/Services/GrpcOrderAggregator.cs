using System.Diagnostics;
using Catalog.Grpc;
using Grpc.Core;
using Orders.Grpc;
using Platform.Aggregator.Models;
using Reviews.Grpc;

namespace Platform.Aggregator.Services;

/// <summary>
/// Лаб. 06: той самий Aggregator Pattern, але через gRPC (HTTP/2, одне мультиплексоване з'єднання на сервіс).
/// Замовлення → паралельно (Task.WhenAll) каталог і відгуки; RpcException Unavailable/DeadlineExceeded → Warnings.
/// </summary>
public class GrpcOrderAggregator(
    OrdersService.OrdersServiceClient orders,
    CatalogService.CatalogServiceClient catalog,
    ReviewsService.ReviewsServiceClient reviews,
    ILogger<GrpcOrderAggregator> logger)
{
    private static readonly ActivitySource Source = new("Platform.Aggregator");
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    public async Task<FullOrderDto?> GetFullOrderAsync(long orderId, CancellationToken ct)
    {
        using var activity = Source.StartActivity("AggregateFullOrderGrpc");
        activity?.SetTag("order.id", orderId);
        var warnings = new List<string>();

        OrderReply order;
        try
        {
            order = await orders.GetOrderAsync(new GetOrderRequest { Id = orderId }, deadline: DateTime.UtcNow + CallTimeout, cancellationToken: ct);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;                                                     // без замовлення агрегувати нічого
        }

        var ids = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var productsTask = SafeAsync(() => catalog.GetProductsByIdsAsync(
            new GetProductsByIdsRequest { Ids = { ids.Select(id => (int)id) } }, deadline: DateTime.UtcNow + CallTimeout, cancellationToken: ct).ResponseAsync,
            "catalog-api", warnings);
        var reviewsTask = SafeAsync(() => reviews.GetForProductsAsync(
            new GetForProductsRequest { ProductIds = { ids }, LatestCount = 3 }, deadline: DateTime.UtcNow + CallTimeout, cancellationToken: ct).ResponseAsync,
            "reviews-api", warnings);
        await Task.WhenAll(productsTask, reviewsTask);                     // паралельно

        var products = (await productsTask)?.Products.ToDictionary(p => (long)p.Id);
        var reviewsByProduct = (await reviewsTask)?.Products.ToDictionary(r => r.ProductId);

        var lines = order.Items.Select(i => new OrderLine(
            i.ProductId, i.ProductName, i.Quantity, (decimal)i.UnitPrice,
            products is not null && products.TryGetValue(i.ProductId, out var p)
                ? new CatalogInfo(p.Sku, (decimal)p.Price, p.AvailableStock, p.Category, string.IsNullOrEmpty(p.Brand) ? null : p.Brand) : null,
            reviewsByProduct is not null && reviewsByProduct.TryGetValue(i.ProductId, out var r)
                ? new ReviewsInfo(r.ReviewsCount > 0 ? r.AverageRating : null, (int)r.ReviewsCount,
                    r.Latest.Where(x => x.ProductId == i.ProductId)
                            .Select(x => new ReviewDto(x.Id, x.ProductId, x.AuthorName, x.Rating, x.Text, x.CreatedAt.ToDateTime())).ToList())
                : null)).ToList();

        if (warnings.Count > 0) activity?.SetTag("aggregation.partial", true);
        logger.LogInformation("Order {OrderId} aggregated via gRPC: {LinesCount} lines, {WarningsCount} warnings", orderId, lines.Count, warnings.Count);

        return new FullOrderDto(new OrderSummary(order.Id, order.CustomerId, order.Status, order.CreatedAt.ToDateTime(), (decimal)order.Total), lines, warnings);
    }

    private async Task<T?> SafeAsync<T>(Func<Task<T>> call, string service, List<string> warnings) where T : class
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await call();
            logger.LogInformation("{Service} responded via gRPC in {Elapsed} ms", service, sw.ElapsedMilliseconds);
            return result;
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded or StatusCode.Internal or StatusCode.Unknown)
        {
            logger.LogWarning("{Service} is unavailable: {GrpcStatus} {Detail} after {Elapsed} ms", service, ex.StatusCode, ex.Status.Detail, sw.ElapsedMilliseconds);
            lock (warnings) warnings.Add($"{service} is unavailable");
            return null;
        }
    }
}
