using System.Text.Json;
using System.Text.Json.Serialization;
using Catalog.Grpc;
using Microsoft.Extensions.Hosting.Grpc;
using Orders.Grpc;
using Platform.Aggregator.Clients;
using Reviews.Grpc;
using Microsoft.Extensions.Http.Resilience;
using Platform.Aggregator.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// Typed HttpClients: "https+http://<ім'я ресурсу>" — HTTPS, якщо доступний, інакше HTTP; CorrelationId додає ServiceDefaults
builder.Services.AddHttpClient<OrdersClient>(c => c.BaseAddress = new("https+http://orders-api"));
builder.Services.AddHttpClient<CatalogClient>(c => c.BaseAddress = new("https+http://catalog-api"));
builder.Services.AddHttpClient<ReviewsClient>(c => c.BaseAddress = new("https+http://reviews-api"));
builder.Services.AddScoped<HttpOrderAggregator>();

// Лаб. 06: gRPC-клієнти з service discovery — "_grpc" = іменований endpoint "grpc" ресурсу в AppHost.
// Фабрика бере HttpClient з налаштуваннями ServiceDefaults: service discovery, resilience, CorrelationIdHandler
// (X-Correlation-Id потрапляє в метадані gRPC-виклику).
builder.Services.AddTransient<GrpcClientLoggingInterceptor>();
builder.Services.AddGrpcClient<OrdersService.OrdersServiceClient>(o => o.Address = new Uri("http://_grpc.orders-api"))
    .AddInterceptor<GrpcClientLoggingInterceptor>();
builder.Services.AddGrpcClient<CatalogService.CatalogServiceClient>(o => o.Address = new Uri("http://_grpc.catalog-api"))
    .AddInterceptor<GrpcClientLoggingInterceptor>();
builder.Services.AddGrpcClient<ReviewsService.ReviewsServiceClient>(o => o.Address = new Uri("http://_grpc.reviews-api"))
    .AddInterceptor<GrpcClientLoggingInterceptor>();
builder.Services.AddScoped<GrpcOrderAggregator>();
builder.Services.AddScoped<CachedFullOrderService>();

// Redis для кешу агрегованих відповідей (ConnectionStrings:redis від Aspire)
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("redis")))
    builder.AddRedisDistributedCache("redis");
else
    builder.Services.AddDistributedMemoryCache();

// Aggregator має відповісти швидко навіть коли один сервіс «висить»: короткі таймаути замість 30 с за замовчуванням
builder.Services.ConfigureAll<HttpStandardResilienceOptions>(o =>
{
    o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
    o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
    o.Retry.MaxRetryAttempts = 1;
    o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
});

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
