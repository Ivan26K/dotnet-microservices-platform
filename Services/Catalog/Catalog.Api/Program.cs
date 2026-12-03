using Microsoft.Extensions.Hosting.Security;
using Microsoft.Extensions.Hosting.Messaging;
using System.Diagnostics;
using Catalog.Api.Caching;
using Catalog.Api.Grpc;
using Catalog.Api.Metrics;
using Catalog.Api.Infrastructure;
using Microsoft.Extensions.Hosting.Caching;
using Microsoft.Extensions.Hosting.Grpc;
using Catalog.Bll.Mapping;
using Catalog.Bll.Services;
using Catalog.Bll.Validation;
using Catalog.Dal;
using Catalog.Dal.Repositories;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// --- Лаб. 05: спільні налаштування платформи (Serilog, OpenTelemetry, health checks, service discovery, CorrelationId)
builder.AddServiceDefaults();
builder.AddJwtAuthentication();               // Лаб. 09: валідація JWT від Auth Service
builder.AddTwoLevelCache("redis");          // L1 IMemoryCache + L2 Redis (Лаб. 06)

// --- DAL: EF Core + Unit of Work (Scoped — один DbContext на запит)
builder.Services.AddDbContext<CatalogDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("CatalogDb")
        ?? throw new InvalidOperationException("Connection string 'CatalogDb' is missing")));
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// --- BLL: сервіси, AutoMapper, FluentValidation (валідатори викликаються явно в контролерах)
// Лаб. 06: кешуючі декоратори поверх сервісів BLL (бізнес-логіка не змінюється)
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<IProductService, CachedProductService>();
builder.Services.AddScoped<ICategoryService, CachedCategoryService>();
builder.Services.AddHostedService<CacheWarmupService>();
builder.Services.AddSingleton<CatalogMetrics>();
builder.AddEventBus("rabbitmq");                                  // Лаб. 08: публікація подій у catalog-events                  // Лаб. 07: бізнес-метрики

// --- Лаб. 07: readiness — SQL Server (Unhealthy) і Redis (Degraded: кеш необов'язковий)
var catalogHealth = builder.Services.AddHealthChecks()
    .AddSqlServer(builder.Configuration.GetConnectionString("CatalogDb")!, name: "sqlserver-catalog", tags: ["ready"], timeout: TimeSpan.FromSeconds(5));
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("redis")))
    catalogHealth.AddRedis(builder.Configuration.GetConnectionString("redis")!, name: "redis", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded,
        tags: ["ready"], timeout: TimeSpan.FromSeconds(3));
builder.Services.AddGrpcHealthChecks();         // gRPC Health Checking Protocol (Лаб. 07)

builder.Services.AddGrpc(o => { o.Interceptors.Add<Microsoft.Extensions.Hosting.Grpc.GrpcServerLoggingInterceptor>(); o.EnableDetailedErrors = builder.Environment.IsDevelopment(); });
builder.UseGrpcPort();                       // окремий HTTP/2-порт для gRPC (Лаб. 06)

builder.Services.AddAutoMapper(cfg =>
{
    cfg.LicenseKey = builder.Configuration["AutoMapper:LicenseKey"];
    cfg.AddProfile<CatalogProfile>();
});
builder.Services.AddValidatorsFromAssemblyContaining<CreateProductDtoValidator>();

// --- Web/API
builder.Services.AddControllers();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier;
    ctx.ProblemDetails.Instance ??= $"{ctx.HttpContext.Request.Method} {ctx.HttpContext.Request.Path}";
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    var xml = Path.Combine(AppContext.BaseDirectory, "Catalog.Api.xml");
    if (File.Exists(xml)) o.IncludeXmlComments(xml);
});

var app = builder.Build();
app.MapDefaultEndpoints();
app.UseApiWriteProtection();               // Лаб. 09: GET — guest, запис — User, DELETE — Admin                 // CorrelationId, /health, /alive

// --- Міграції + програмний сідінг (вимикається в production або через Seed:Enabled=false)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    await db.Database.MigrateAsync();
    if (!app.Environment.IsProduction() || app.Configuration.GetValue<bool>("Seed:Enabled"))
        await DbInitializer.SeedAsync(db, app.Logger);
}

app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapGrpcService<CatalogGrpcService>();
app.MapGrpcHealthChecksService();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();

public partial class Program;
