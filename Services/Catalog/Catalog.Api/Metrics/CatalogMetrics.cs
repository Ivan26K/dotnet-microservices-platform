using System.Diagnostics.Metrics;

namespace Catalog.Api.Metrics;

/// <summary>Бізнес-метрики каталогу (Meter "Catalog.Api"): зміни залишків і тривалість операцій.</summary>
public sealed class CatalogMetrics
{
    public const string MeterName = "Catalog.Api";
    private readonly Counter<long> _stockChanges;
    private readonly Counter<long> _productsChanged;
    private readonly Histogram<double> _duration;

    public CatalogMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _stockChanges = meter.CreateCounter<long>("catalog.stock.changes", unit: "{item}", description: "Кількість одиниць товару, доданих/списаних");
        _productsChanged = meter.CreateCounter<long>("catalog.products.changed", unit: "{product}");
        _duration = meter.CreateHistogram<double>("catalog.operation.duration", unit: "ms");
    }

    public void Stock(string direction, int quantity) => _stockChanges.Add(quantity, new KeyValuePair<string, object?>("direction", direction));
    public void ProductChanged(string operation) => _productsChanged.Add(1, new KeyValuePair<string, object?>("operation", operation));
    public void Duration(string operation, string result, double ms)
        => _duration.Record(ms, new KeyValuePair<string, object?>("operation", operation), new KeyValuePair<string, object?>("result", result));
}
