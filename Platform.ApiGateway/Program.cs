using System.Diagnostics;
using Yarp.ReverseProxy.Model;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();                       // Serilog, OpenTelemetry, health, service discovery

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();      // http://orders-api → реальна адреса від Aspire

var app = builder.Build();
app.MapDefaultEndpoints();                          // CorrelationId-middleware ДО MapReverseProxy, /health, /alive

// Логування рішення про маршрутизацію, тривалості, розміру та помилок недоступних сервісів
app.Use(async (context, next) =>
{
    var sw = Stopwatch.StartNew();
    await next();
    var proxy = context.Features.Get<IReverseProxyFeature>();
    var route = proxy?.Route.Config.RouteId;
    var cluster = proxy?.Cluster?.Config.ClusterId;
    var destination = proxy?.ProxiedDestination?.Model.Config.Address;
    var error = context.GetForwarderErrorFeature();
    if (error is not null)
        app.Logger.LogError(error.Exception, "{Method} {Path} -> route {Route} cluster {Cluster} failed: {ForwarderError} in {Elapsed} ms",
            context.Request.Method, context.Request.Path, route, cluster, error.Error, sw.ElapsedMilliseconds);
    else
        app.Logger.LogInformation("{Method} {Path} -> route {Route} cluster {Cluster} ({Destination}): {StatusCode}, {ResponseSize} bytes in {Elapsed} ms",
            context.Request.Method, context.Request.Path, route, cluster, destination, context.Response.StatusCode,
            context.Response.ContentLength, sw.ElapsedMilliseconds);
});

app.MapReverseProxy();
app.MapGet("/", () => Results.Ok(new { service = "gateway", routes = new[] { "/api/orders", "/api/customers", "/api/products", "/api/categories", "/api/reviews", "/api/aggregator" } }));

app.Run();
