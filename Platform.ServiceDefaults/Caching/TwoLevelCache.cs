using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.Hosting.Caching;

/// <summary>Налаштування запису: L1 (пам'ять) завжди коротший за L2 (Redis).</summary>
public sealed record CacheEntrySettings(TimeSpan L1, TimeSpan L2, bool SlidingL1 = false)
{
    public static readonly CacheEntrySettings Default = new(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10), SlidingL1: true);
    public static readonly CacheEntrySettings Reference = new(TimeSpan.FromMinutes(5), TimeSpan.FromHours(1));   // довідники
}

/// <summary>Дворівневий cache-aside: L1 IMemoryCache → L2 IDistributedCache (Redis) → джерело (БД).</summary>
public interface ITwoLevelCache
{
    Task<T?> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T?>> factory, CacheEntrySettings? settings, CancellationToken ct);
    Task InvalidateAsync(string key, string reason, CancellationToken ct);
}

/// <summary>Лічильники кешу як метрики OpenTelemetry (видно в Dashboard → Metrics) + статистика для health check.</summary>
public sealed class CacheMetrics
{
    public const string MeterName = "Platform.Cache";
    internal static readonly ActivitySource Source = new(MeterName);
    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Hits = Meter.CreateCounter<long>("platform.cache.hits", description: "Cache hits by level");
    private static readonly Counter<long> Misses = Meter.CreateCounter<long>("platform.cache.misses", description: "Misses on all levels (read from source)");
    private static readonly Counter<long> Invalidations = Meter.CreateCounter<long>("platform.cache.invalidations");
    private static readonly Counter<long> Errors = Meter.CreateCounter<long>("platform.cache.l2_errors", description: "Redis failures (fallback to source)");

    private long _l1, _l2, _miss, _inv, _err;
    public void Hit(string level, string prefix) { Hits.Add(1, new("level", level), new("key_prefix", prefix)); Interlocked.Increment(ref level == "L1" ? ref _l1 : ref _l2); }
    public void Miss(string prefix) { Misses.Add(1, new KeyValuePair<string, object?>("key_prefix", prefix)); Interlocked.Increment(ref _miss); }
    public void Invalidated(string prefix) { Invalidations.Add(1, new KeyValuePair<string, object?>("key_prefix", prefix)); Interlocked.Increment(ref _inv); }
    public void L2Error() { Errors.Add(1); Interlocked.Increment(ref _err); }

    public IReadOnlyDictionary<string, object> Snapshot()
    {
        long l1 = Interlocked.Read(ref _l1), l2 = Interlocked.Read(ref _l2), miss = Interlocked.Read(ref _miss), total = l1 + l2 + miss;
        return new Dictionary<string, object>
        {
            ["l1Hits"] = l1, ["l2Hits"] = l2, ["misses"] = miss, ["invalidations"] = Interlocked.Read(ref _inv),
            ["l2Errors"] = Interlocked.Read(ref _err), ["hitRatio"] = total == 0 ? 0 : Math.Round((double)(l1 + l2) / total, 3)
        };
    }
}

public sealed class TwoLevelCache(IMemoryCache memory, IDistributedCache distributed, CacheMetrics metrics, ILogger<TwoLevelCache> logger) : ITwoLevelCache
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private long _l2DisabledUntilTicks;   // якщо Redis недоступний — 30 с не звертаємось до нього (сервіс працює далі, лише повільніше)

    public async Task<T?> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T?>> factory, CacheEntrySettings? settings, CancellationToken ct)
    {
        settings ??= CacheEntrySettings.Default;
        var prefix = Prefix(key);
        using var activity = CacheMetrics.Source.StartActivity("cache get");
        activity?.SetTag("cache.key", key);

        if (memory.TryGetValue(key, out T? value))                                     // L1
        {
            metrics.Hit("L1", prefix); activity?.SetTag("cache.hit", "L1");
            logger.LogDebug("Cache hit {CacheLevel} {CacheKey}", "L1", key);
            return value;
        }

        if (L2Available())                                                            // L2
        {
            try
            {
                var bytes = await distributed.GetAsync(key, ct);
                if (bytes is not null)
                {
                    value = JsonSerializer.Deserialize<T>(bytes, Json);
                    SetL1(key, value, settings);                                       // заповнюємо L1 на зворотному шляху
                    metrics.Hit("L2", prefix); activity?.SetTag("cache.hit", "L2");
                    logger.LogDebug("Cache hit {CacheLevel} {CacheKey}, {SizeBytes} bytes", "L2", key, bytes.Length);
                    return value;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { L2Failed(ex, key); }
        }

        metrics.Miss(prefix); activity?.SetTag("cache.hit", "miss");
        logger.LogDebug("Cache miss {CacheKey}", key);
        value = await factory(ct);                                                    // джерело (БД / інший сервіс)
        if (value is null) return default;

        if (L2Available())
        {
            try
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json);
                await distributed.SetAsync(key, bytes, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = settings.L2 }, ct);
                logger.LogDebug("Cache set {CacheKey}, L1 {L1Ttl}, L2 {L2Ttl}, {SizeBytes} bytes", key, settings.L1, settings.L2, bytes.Length);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { L2Failed(ex, key); }
        }
        SetL1(key, value, settings);
        return value;
    }

    public async Task InvalidateAsync(string key, string reason, CancellationToken ct)
    {
        memory.Remove(key);
        if (L2Available())
        {
            try { await distributed.RemoveAsync(key, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { L2Failed(ex, key); }
        }
        metrics.Invalidated(Prefix(key));
        logger.LogInformation("Cache invalidated {CacheKey}, reason {Reason}", key, reason);
    }

    private void SetL1<T>(string key, T value, CacheEntrySettings s)
    {
        var o = new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = s.SlidingL1 ? s.L1 * 5 : s.L1 };
        if (s.SlidingL1) o.SlidingExpiration = s.L1;
        if (o.AbsoluteExpirationRelativeToNow > s.L2) o.AbsoluteExpirationRelativeToNow = s.L2;  // L1 не переживає L2
        memory.Set(key, value, o);
    }

    private bool L2Available() => DateTime.UtcNow.Ticks > Interlocked.Read(ref _l2DisabledUntilTicks);

    private void L2Failed(Exception ex, string key)
    {
        metrics.L2Error();
        Interlocked.Exchange(ref _l2DisabledUntilTicks, DateTime.UtcNow.AddSeconds(30).Ticks);
        logger.LogWarning("Redis (L2) unavailable for {CacheKey}: {Error}. Falling back to L1 + source for 30 s", key, ex.Message);
    }

    private static string Prefix(string key)
    {
        var parts = key.Split(':');
        return parts.Length >= 2 ? $"{parts[0]}:{parts[1]}" : key;
    }
}

/// <summary>Статистика кешу у /health (hit ratio, помилки Redis).</summary>
public sealed class CacheStatsHealthCheck(CacheMetrics metrics) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var data = metrics.Snapshot();
        return Task.FromResult(HealthCheckResult.Healthy($"hit ratio {data["hitRatio"]}", data));
    }
}

public static class CachingExtensions
{
    /// <summary>L1 IMemoryCache (з лімітом розміру) + L2 Redis через Aspire-інтеграцію (ConnectionStrings:redis).</summary>
    public static TBuilder AddTwoLevelCache<TBuilder>(this TBuilder builder, string redisConnectionName = "redis") where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddMemoryCache(o => { o.SizeLimit = 10_000; o.CompactionPercentage = 0.25; });
        if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(redisConnectionName)))
            builder.AddRedisDistributedCache(redisConnectionName, s => s.DisableHealthChecks = true);  // HC з Degraded реєструє сервіс (Лаб. 07)          // IDistributedCache + health check + трасування Redis
        else
            builder.Services.AddDistributedMemoryCache();                   // запуск без Aspire/Redis
        builder.Services.AddSingleton<CacheMetrics>();
        builder.Services.AddSingleton<ITwoLevelCache, TwoLevelCache>();
        builder.Services.AddHealthChecks().AddCheck<CacheStatsHealthCheck>("cache-stats");
        return builder;
    }
}
