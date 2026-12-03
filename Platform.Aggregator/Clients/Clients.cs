using System.Net;
using Platform.Aggregator.Models;

namespace Platform.Aggregator.Clients;

/// <summary>Typed HttpClient до orders-api (адреса — логічне ім'я, резолвиться service discovery).</summary>
public class OrdersClient(HttpClient http, ILogger<OrdersClient> logger)
{
    public async Task<OrderDto?> GetOrderAsync(long id, CancellationToken ct)
    {
        logger.LogInformation("Calling orders-api for order {OrderId}", id);
        using var resp = await http.GetAsync($"/api/orders/{id}", ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) return null;
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<OrderDto>(ct);
    }
}

public class CatalogClient(HttpClient http, ILogger<CatalogClient> logger)
{
    public async Task<IReadOnlyList<ProductDto>> GetProductsAsync(IEnumerable<long> ids, CancellationToken ct)
    {
        var list = ids.ToList();
        logger.LogInformation("Calling catalog-api for products {ProductIds}", list);
        var tasks = list.Select(async id =>
        {
            using var resp = await http.GetAsync($"/api/products/{id}", ct);
            if (resp.StatusCode == HttpStatusCode.NotFound) return null;
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadFromJsonAsync<ProductDto>(ct);
        });
        return (await Task.WhenAll(tasks)).OfType<ProductDto>().ToList();
    }
}

public class ReviewsClient(HttpClient http, ILogger<ReviewsClient> logger)
{
    private record Paged(IReadOnlyList<ReviewDto> Items, long TotalCount);

    public async Task<IReadOnlyDictionary<long, ReviewsInfo>> GetForProductsAsync(IEnumerable<long> ids, CancellationToken ct)
    {
        var list = ids.ToList();
        logger.LogInformation("Calling reviews-api for products {ProductIds}", list);
        var tasks = list.Select(async id =>
        {
            var ratingTask = http.GetFromJsonAsync<ProductRatingDto>($"/api/products/{id}/rating", ct);
            var latestTask = http.GetFromJsonAsync<Paged>($"/api/reviews?productId={id}&pageSize=3&sortBy=createdAt&sortDir=desc", ct);
            await Task.WhenAll(ratingTask, latestTask);
            var rating = await ratingTask;
            var latest = await latestTask;
            return (id, info: new ReviewsInfo(rating is { ReviewsCount: > 0 } ? rating.Average : null,
                                              rating?.ReviewsCount ?? 0, latest?.Items ?? []));
        });
        return (await Task.WhenAll(tasks)).ToDictionary(x => x.id, x => x.info);
    }
}
