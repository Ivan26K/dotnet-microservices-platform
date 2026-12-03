using System.Diagnostics.Metrics;

namespace Platform.Aggregator.Metrics;

/// <summary>Бізнес-метрики Aggregator (Meter "Platform.Aggregator"): результат агрегації й тривалість.</summary>
public sealed class AggregatorMetrics
{
    public const string MeterName = "Platform.Aggregator";
    private readonly Counter<long> _requests;
    private readonly Histogram<double> _duration;

    public AggregatorMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _requests = meter.CreateCounter<long>("aggregator.requests", unit: "{request}", description: "Агрегації за транспортом і результатом");
        _duration = meter.CreateHistogram<double>("aggregator.duration", unit: "ms");
    }

    /// <param name="result">full | partial | not_found | cache_hit</param>
    public void Record(string transport, string result, double ms)
    {
        var tags = new System.Diagnostics.TagList { { "transport", transport }, { "result", result } };
        _requests.Add(1, tags);
        _duration.Record(ms, tags);
    }
}
