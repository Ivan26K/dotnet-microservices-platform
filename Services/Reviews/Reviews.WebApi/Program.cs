using Microsoft.Extensions.Hosting.Security;
using Microsoft.Extensions.Hosting.Messaging;
using System.Diagnostics;
using Reviews.Application;
using Reviews.Infrastructure;
using Reviews.Infrastructure.Persistence;
using Reviews.Infrastructure.Seeding;
using Microsoft.Extensions.Hosting.Grpc;
using Reviews.WebApi.Grpc;
using Reviews.WebApi.Metrics;
using Reviews.WebApi.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Лаб. 05: спільні налаштування платформи (Serilog, OpenTelemetry, health checks, service discovery, CorrelationId)
builder.AddServiceDefaults();
builder.AddJwtAuthentication();               // Лаб. 09: валідація JWT від Auth Service

// DI — по методу розширення на кожен шар
builder.Services.AddApplication(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);

// Лаб. 07: бізнес-метрики через MediatR-поведінку + readiness MongoDB
builder.Services.AddSingleton<ReviewsMetrics>();

// Лаб. 08: RabbitMQ + споживач подій Каталогу (оновлення productName у відгуках)
builder.AddEventBus("rabbitmq");
builder.Services.AddHostedService<Reviews.WebApi.Messaging.CatalogSyncConsumer>();
builder.Services.AddTransient(typeof(MediatR.IPipelineBehavior<,>), typeof(MetricsBehavior<,>));
builder.Services.AddHealthChecks()
    .AddMongoDb(sp => sp.GetRequiredService<MongoDbContext>().Database, name: "mongodb-reviews", tags: ["ready"], timeout: TimeSpan.FromSeconds(5));
builder.Services.AddGrpcHealthChecks();         // gRPC Health Checking Protocol (Лаб. 07)


// Лаб. 06: gRPC-API для внутрішніх викликів
builder.Services.AddGrpc(o => { o.Interceptors.Add<Microsoft.Extensions.Hosting.Grpc.GrpcServerLoggingInterceptor>(); o.EnableDetailedErrors = builder.Environment.IsDevelopment(); });
builder.UseGrpcPort();                       // окремий HTTP/2-порт для gRPC (Лаб. 06)


builder.Services.AddControllers();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier;
    ctx.ProblemDetails.Instance ??= $"{ctx.HttpContext.Request.Method} {ctx.HttpContext.Request.Path}";
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => o.CustomSchemaIds(t => t.FullName!.Replace("+", ".")));

var app = builder.Build();
app.MapDefaultEndpoints();
app.UseApiWriteProtection();               // Лаб. 09: GET — guest, запис — User, DELETE — Admin                 // CorrelationId, /health, /alive

// Індекси + ідемпотентний сідінг при старті
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<IndexCreationService>().CreateIndexesAsync();
    var mongo = app.Configuration.GetSection(MongoDbOptions.Section).Get<MongoDbOptions>() ?? new MongoDbOptions();
    if (mongo.SeedOnStartup)
        await scope.ServiceProvider.GetRequiredService<IDataSeeder>().SeedAsync();
}

app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapGrpcService<ReviewsGrpcService>();
app.MapGrpcHealthChecksService();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();

public partial class Program;
