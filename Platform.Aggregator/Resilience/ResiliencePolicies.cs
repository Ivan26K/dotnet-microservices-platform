using Grpc.Core;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Platform.Aggregator.Resilience;

/// <summary>Параметри однієї HTTP-політики (обґрунтування — у README, Лаб. 07).</summary>
public sealed record HttpPolicy(
    string Name, int Retries, TimeSpan BaseDelay, TimeSpan AttemptTimeout, TimeSpan TotalTimeout,
    double FailureRatio, int MinimumThroughput, TimeSpan SamplingDuration, TimeSpan BreakDuration);

public static class ResiliencePolicies
{
    // Каталог — критичний: більше повторів і чутливіший circuit breaker (без цін і залишків картка неповна)
    public static readonly HttpPolicy Catalog = new("catalog-http", Retries: 4, BaseDelay: TimeSpan.FromMilliseconds(200),
        AttemptTimeout: TimeSpan.FromSeconds(2), TotalTimeout: TimeSpan.FromSeconds(12),
        FailureRatio: 0.3, MinimumThroughput: 3, SamplingDuration: TimeSpan.FromSeconds(10), BreakDuration: TimeSpan.FromSeconds(15));

    // Замовлення — основа відповіді: помірні повтори
    public static readonly HttpPolicy Orders = new("orders-http", Retries: 2, BaseDelay: TimeSpan.FromMilliseconds(200),
        AttemptTimeout: TimeSpan.FromSeconds(2), TotalTimeout: TimeSpan.FromSeconds(7),
        FailureRatio: 0.5, MinimumThroughput: 5, SamplingDuration: TimeSpan.FromSeconds(10), BreakDuration: TimeSpan.FromSeconds(10));

    // Відгуки — некритичні: один повтор, короткі таймаути → швидка часткова відповідь
    public static readonly HttpPolicy Reviews = new("reviews-http", Retries: 1, BaseDelay: TimeSpan.FromMilliseconds(100),
        AttemptTimeout: TimeSpan.FromSeconds(1), TotalTimeout: TimeSpan.FromSeconds(2.5),
        FailureRatio: 0.5, MinimumThroughput: 3, SamplingDuration: TimeSpan.FromSeconds(5), BreakDuration: TimeSpan.FromSeconds(10));

    /// <summary>
    /// Прибирає стандартний обробник з ServiceDefaults (щоб не нашаровувати) і додає власний з параметрами політики.
    /// Повтори лише для ідемпотентних методів; переходи circuit breaker і повтори логуються.
    /// </summary>
    public static IHttpClientBuilder AddPolicy(this IHttpClientBuilder builder, HttpPolicy p)
    {
        builder.RemoveAllResilienceHandlers();
        builder.AddStandardResilienceHandler().Configure((o, sp) =>
        {
            var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger($"Resilience.{p.Name}");

            o.Retry.MaxRetryAttempts = p.Retries;
            o.Retry.Delay = p.BaseDelay;
            o.Retry.BackoffType = DelayBackoffType.Exponential;
            o.Retry.UseJitter = true;
            o.Retry.DisableForUnsafeHttpMethods();                          // POST/PUT/DELETE не повторюються
            o.Retry.OnRetry = a =>
            {
                log.LogWarning("Retry {Attempt}/{MaxRetries} for {Pipeline} in {Delay} ms: {Outcome}",
                    a.AttemptNumber + 1, p.Retries, p.Name, a.RetryDelay.TotalMilliseconds, Describe(a.Outcome));
                return default;
            };

            o.AttemptTimeout.Timeout = p.AttemptTimeout;
            o.TotalRequestTimeout.Timeout = p.TotalTimeout;                 // > сума спроб і затримок

            o.CircuitBreaker.FailureRatio = p.FailureRatio;
            o.CircuitBreaker.MinimumThroughput = p.MinimumThroughput;      // на стенді мало запитів — інакше CB не спрацює
            o.CircuitBreaker.SamplingDuration = p.SamplingDuration;        // ≥ 2 × AttemptTimeout
            o.CircuitBreaker.BreakDuration = p.BreakDuration;
            o.CircuitBreaker.OnOpened = a =>
            {
                log.LogError("Circuit breaker {Pipeline} OPENED for {BreakDuration} s: {Outcome}", p.Name, a.BreakDuration.TotalSeconds, Describe(a.Outcome));
                return default;
            };
            o.CircuitBreaker.OnHalfOpened = _ => { log.LogWarning("Circuit breaker {Pipeline} HALF-OPEN: trial request", p.Name); return default; };
            o.CircuitBreaker.OnClosed = _ => { log.LogInformation("Circuit breaker {Pipeline} CLOSED", p.Name); return default; };
        });
        return builder;
    }

    /// <summary>
    /// gRPC: HTTP-обробник бачить відповідь 200 навіть для статусу Unavailable, тому повтори задаються
    /// в ServiceConfig каналу (RetryPolicy gRPC), а HTTP resilience з клієнта прибирається.
    /// </summary>
    public static IHttpClientBuilder AddGrpcRetryPolicy(this IHttpClientBuilder builder, int maxAttempts)
    {
        builder.RemoveAllResilienceHandlers();
        builder.ConfigureChannel(o => o.ServiceConfig = new ServiceConfig
        {
            MethodConfigs =
            {
                new MethodConfig
                {
                    Names = { MethodName.Default },
                    RetryPolicy = new RetryPolicy
                    {
                        MaxAttempts = maxAttempts,                          // включно з першою спробою
                        InitialBackoff = TimeSpan.FromMilliseconds(200),
                        MaxBackoff = TimeSpan.FromSeconds(1),
                        BackoffMultiplier = 2,
                        RetryableStatusCodes = { StatusCode.Unavailable }   // лише тимчасова недоступність
                    }
                }
            }
        });
        return builder;
    }

    private static string Describe(Outcome<HttpResponseMessage> outcome)
        => outcome.Exception?.GetType().Name ?? $"HTTP {(int?)outcome.Result?.StatusCode}";
}
