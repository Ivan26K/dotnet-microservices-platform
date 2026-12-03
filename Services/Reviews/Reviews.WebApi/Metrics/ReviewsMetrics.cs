using System.Diagnostics;
using System.Diagnostics.Metrics;
using MediatR;

namespace Reviews.WebApi.Metrics;

/// <summary>Бізнес-метрики відгуків (Meter "Reviews.Api"): команди/запити CQRS за типом і результатом.</summary>
public sealed class ReviewsMetrics
{
    public const string MeterName = "Reviews.Api";
    private readonly Counter<long> _requests;
    private readonly Counter<long> _reviewsCreated;
    private readonly Histogram<double> _duration;

    public ReviewsMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _requests = meter.CreateCounter<long>("reviews.requests", unit: "{request}", description: "Команди й запити MediatR");
        _reviewsCreated = meter.CreateCounter<long>("reviews.created", unit: "{review}");
        _duration = meter.CreateHistogram<double>("reviews.request.duration", unit: "ms");
    }

    public void Record(string request, string kind, string result, double ms)
    {
        var tags = new TagList { { "request", request }, { "kind", kind }, { "result", result } };
        _requests.Add(1, tags);
        _duration.Record(ms, tags);
        if (request == "CreateReviewCommand" && result == "success") _reviewsCreated.Add(1);
    }
}

/// <summary>MediatR-поведінка: вимірює кожну команду/запит (тег request — ім'я типу, мала кардинальність).</summary>
public sealed class MetricsBehavior<TRequest, TResponse>(ReviewsMetrics metrics) : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var name = typeof(TRequest).Name;
        var kind = name.EndsWith("Command") ? "command" : "query";
        var sw = Stopwatch.StartNew();
        try
        {
            var response = await next(ct);
            metrics.Record(name, kind, "success", sw.Elapsed.TotalMilliseconds);
            return response;
        }
        catch (Exception ex)
        {
            metrics.Record(name, kind, ex.GetType().Name.Replace("Exception", "").ToLowerInvariant(), sw.Elapsed.TotalMilliseconds);
            throw;
        }
    }
}
