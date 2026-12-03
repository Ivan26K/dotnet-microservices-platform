using System.Text.Json;
using System.Text.Json.Serialization;
using Catalog.Grpc;
using Microsoft.Extensions.Hosting.Grpc;
using Orders.Grpc;
using Platform.Aggregator.Clients;
using Reviews.Grpc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Platform.Aggregator.Health;
using Platform.Aggregator.Metrics;
using Platform.Aggregator.Resilience;
using Platform.Aggregator.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// Typed HttpClients: "https+http://<ім'я ресурсу>" — HTTPS, якщо доступний, інакше HTTP; CorrelationId додає ServiceDefaults
// Лаб. 07: власна resilience-політика для кожного клієнта відповідно до критичності сервісу (без нашарування)
builder.Services.AddHttpClient<OrdersClient>(c => c.BaseAddress = new("https+http://orders-api")).AddPolicy(ResiliencePolicies.Orders);
builder.Services.AddHttpClient<CatalogClient>(c => c.BaseAddress = new("https+http://catalog-api")).AddPolicy(ResiliencePolicies.Catalog);
builder.Services.AddHttpClient<ReviewsClient>(c => c.BaseAddress = new("https+http://reviews-api")).AddPolicy(ResiliencePolicies.Reviews);
builder.Services.AddScoped<HttpOrderAggregator>();

// Лаб. 06: gRPC-клієнти з service discovery — "_grpc" = іменований endpoint "grpc" ресурсу в AppHost.
// Фабрика бере HttpClient з налаштуваннями ServiceDefaults: service discovery, resilience, CorrelationIdHandler
// (X-Correlation-Id потрапляє в метадані gRPC-виклику).
builder.Services.AddTransient<GrpcClientLoggingInterceptor>();
// gRPC: повтори — RetryPolicy у ServiceConfig каналу (Лаб. 07); кількість спроб — за критичністю
builder.Services.AddGrpcClient<OrdersService.OrdersServiceClient>(o => o.Address = new Uri("http://_grpc.orders-api"))
    .AddInterceptor<GrpcClientLoggingInterceptor>().AddGrpcRetryPolicy(maxAttempts: 3);
builder.Services.AddGrpcClient<CatalogService.CatalogServiceClient>(o => o.Address = new Uri("http://_grpc.catalog-api"))
    .AddInterceptor<GrpcClientLoggingInterceptor>().AddGrpcRetryPolicy(maxAttempts: 4);
builder.Services.AddGrpcClient<ReviewsService.ReviewsServiceClient>(o => o.Address = new Uri("http://_grpc.reviews-api"))
    .AddInterceptor<GrpcClientLoggingInterceptor>().AddGrpcRetryPolicy(maxAttempts: 2);

// Лаб. 07: gRPC health-клієнти + readiness-перевірки залежностей (відгуки некритичні → Degraded)
foreach (var svc in new[] { "orders-api", "catalog-api", "reviews-api" })
    builder.Services.AddGrpcClient<Grpc.Health.V1.Health.HealthClient>($"{svc}-health", o => o.Address = new Uri($"http://_grpc.{svc}"))
        .RemoveAllResilienceHandlers();
builder.Services.AddHealthChecks()
    .AddTypeActivatedCheck<GrpcServiceHealthCheck>("grpc-orders-api", HealthStatus.Unhealthy, ["ready"], "orders-api-health")
    .AddTypeActivatedCheck<GrpcServiceHealthCheck>("grpc-catalog-api", HealthStatus.Unhealthy, ["ready"], "catalog-api-health")
    .AddTypeActivatedCheck<GrpcServiceHealthCheck>("grpc-reviews-api", HealthStatus.Degraded, ["ready"], "reviews-api-health");
builder.Services.AddSingleton<AggregatorMetrics>();
builder.Services.AddScoped<GrpcOrderAggregator>();
builder.Services.AddScoped<CachedFullOrderService>();

// Redis для кешу агрегованих відповідей (ConnectionStrings:redis від Aspire)
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("redis")))
    builder.AddRedisDistributedCache("redis", st => st.DisableHealthChecks = true);   // кеш необов'язковий
else
    builder.Services.AddDistributedMemoryCache();


builder.Services.AddControllers().AddJsonOptions(o =>
{
    o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.MapDefaultEndpoints();
app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.Run();
