using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Platform.Aggregator.Models;

namespace Platform.Aggregator.Services;

/// <summary>
/// Кеш агрегованої відповіді в Redis (aggregator:order:{id}:full, TTL 30 с — коротший за кеші сервісів).
/// Перевіряється ДО паралельних gRPC-викликів; часткові відповіді (з Warnings) не кешуються.
/// </summary>
public class CachedFullOrderService(GrpcOrderAggregator aggregator, IDistributedCache cache, ILogger<CachedFullOrderService> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string Key(long id) => $"aggregator:order:{id}:full";

    public async Task<(FullOrderDto? Dto, bool FromCache)> GetAsync(long orderId, CancellationToken ct)
    {
        var key = Key(orderId);
        try
        {
            var cached = await cache.GetAsync(key, ct);
            if (cached is not null)
            {
                logger.LogInformation("Aggregator cache hit {CacheKey}", key);
                return (JsonSerializer.Deserialize<FullOrderDto>(cached, Json), true);
            }
            logger.LogInformation("Aggregator cache miss {CacheKey}", key);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Redis unavailable, aggregating without cache: {Error}", ex.Message);
        }

        var result = await aggregator.GetFullOrderAsync(orderId, ct);
        if (result is not null && result.Warnings.Count == 0)
        {
            try
            {
                await cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(result, Json),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30) }, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("Redis unavailable, result not cached: {Error}", ex.Message);
            }
        }
        return (result, false);
    }

    public Task InvalidateAsync(long orderId, CancellationToken ct) => cache.RemoveAsync(Key(orderId), ct);
}
