using Microsoft.Extensions.Hosting.Security;
using Microsoft.Extensions.Hosting.Messaging;
using System.Diagnostics;
using Microsoft.Extensions.Hosting.Grpc;
using Orders.Api.Grpc;
using Orders.Api.Metrics;
using Orders.Api.Infrastructure;
using Orders.Bll.Mapping;
using Orders.Bll.Services;
using Orders.Dal;
using Orders.Dal.Abstractions;
using Orders.Dal.Ado;
using Orders.Dal.Dapper;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// --- Конфігурація: рядок підключення з appsettings.json, перевизначається змінною ConnectionStrings__OrdersDb
_ = builder.Configuration.GetConnectionString("OrdersDb")
    ?? throw new InvalidOperationException("Connection string 'OrdersDb' is missing");

// --- Лаб. 05: спільні налаштування платформи (Serilog, OpenTelemetry, health checks, service discovery, CorrelationId)
builder.AddServiceDefaults();
builder.AddJwtAuthentication();               // Лаб. 09: валідація JWT від Auth Service

// --- DAL: одне з'єднання та один Unit of Work на HTTP-запит (Scoped)
builder.Services.AddScoped<DbSession>();
builder.Services.AddScoped<IDbSession>(sp => sp.GetRequiredService<DbSession>());
builder.Services.AddScoped<ICustomerRepository, AdoCustomerRepository>();   // чистий ADO.NET
builder.Services.AddScoped<IProductRepository, DapperProductRepository>();  // Dapper
builder.Services.AddScoped<IOrderRepository, DapperOrderRepository>();      // Dapper
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// --- BLL: AutoMapper (профілі зібрані в Orders.Bll.Mapping) і сервіси
builder.Services.AddAutoMapper(cfg =>
{
    cfg.LicenseKey = builder.Configuration["AutoMapper:LicenseKey"];
    cfg.AddProfile<OrdersProfile>();
});
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<IOrderService, MeteredOrderService>();   // Лаб. 07: бізнес-метрики (декоратор)
builder.Services.AddSingleton<OrdersMetrics>();
builder.Services.AddHostedService<PendingOrdersRefresher>();

// --- Лаб. 08: RabbitMQ (IConnection від Aspire) + споживач подій Каталогу
builder.AddEventBus("rabbitmq");
builder.Services.AddHostedService<Orders.Api.Messaging.CatalogSyncConsumer>();

// --- Лаб. 07: readiness — SQL Server (тег "ready", таймаут 5 с)
builder.Services.AddHealthChecks()
    .AddSqlServer(builder.Configuration.GetConnectionString("OrdersDb")!, name: "sqlserver-orders", tags: ["ready"], timeout: TimeSpan.FromSeconds(5));
builder.Services.AddGrpcHealthChecks();         // gRPC Health Checking Protocol (Лаб. 07)


// --- Лаб. 06: gRPC-API для внутрішніх викликів
builder.Services.AddGrpc(o => { o.Interceptors.Add<Microsoft.Extensions.Hosting.Grpc.GrpcServerLoggingInterceptor>(); o.EnableDetailedErrors = builder.Environment.IsDevelopment(); });
builder.UseGrpcPort();                       // окремий HTTP/2-порт для gRPC (Лаб. 06)


// --- Web/API
builder.Services.AddControllers();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier;
    ctx.ProblemDetails.Instance ??= $"{ctx.HttpContext.Request.Method} {ctx.HttpContext.Request.Path}";
});
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    var xml = Path.Combine(AppContext.BaseDirectory, "Orders.Api.xml");
    if (File.Exists(xml)) o.IncludeXmlComments(xml);
});

var app = builder.Build();
app.MapDefaultEndpoints();
app.UseApiWriteProtection();               // Лаб. 09: GET — guest, запис — User, DELETE — Admin                 // CorrelationId, /health, /alive

if (!app.Configuration.GetValue<bool>("SkipDbInit"))
    await DbInitializer.InitializeAsync(app.Configuration, app.Logger);

app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapGrpcService<OrdersGrpcService>();
app.MapGrpcHealthChecksService();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();

public partial class Program;
