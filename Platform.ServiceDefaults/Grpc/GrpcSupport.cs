using System.Diagnostics;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.Hosting.Grpc;

public static class GrpcHostingExtensions
{
    /// <summary>
    /// REST лишається на endpoint-ах з ASPNETCORE_URLS (HTTP/1.1), а gRPC без TLS отримує окремий порт лише з HTTP/2
    /// (GRPC_PORT задає AppHost через WithHttpEndpoint(name: "grpc", env: "GRPC_PORT")).
    /// </summary>
    public static WebApplicationBuilder UseGrpcPort(this WebApplicationBuilder builder)
    {
        var grpcPort = builder.Configuration.GetValue<int?>("GRPC_PORT");
        if (grpcPort is null) return builder;
        var urls = (builder.Configuration["urls"] ?? builder.Configuration["ASPNETCORE_URLS"] ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        builder.WebHost.ConfigureKestrel(k =>
        {
            foreach (var url in urls)
            {
                var uri = new Uri(url.Replace("://*", "://localhost").Replace("://+", "://localhost"));
                if (uri.Scheme == Uri.UriSchemeHttps) k.ListenLocalhost(uri.Port, l => { l.Protocols = HttpProtocols.Http1AndHttp2; l.UseHttps(); });
                else k.ListenLocalhost(uri.Port, l => l.Protocols = HttpProtocols.Http1);
            }
            k.ListenLocalhost(grpcPort.Value, l => l.Protocols = HttpProtocols.Http2);
        });
        return builder;
    }
}

/// <summary>Серверний interceptor: структурований лог кожного gRPC-виклику (метод, статус, тривалість).</summary>
public sealed class GrpcServerLoggingInterceptor(ILogger<GrpcServerLoggingInterceptor> logger) : Interceptor
{
    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request, ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var response = await continuation(request, context);
            logger.LogInformation("gRPC {GrpcMethod} completed {GrpcStatus} in {Elapsed} ms", context.Method, StatusCode.OK, sw.ElapsedMilliseconds);
            return response;
        }
        catch (RpcException ex)
        {
            logger.LogWarning("gRPC {GrpcMethod} failed {GrpcStatus}: {Detail} in {Elapsed} ms", context.Method, ex.StatusCode, ex.Status.Detail, sw.ElapsedMilliseconds);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "gRPC {GrpcMethod} failed with unhandled exception in {Elapsed} ms", context.Method, sw.ElapsedMilliseconds);
            throw new RpcException(new Status(StatusCode.Internal, "Internal server error"));
        }
    }
}

/// <summary>Клієнтський interceptor: лог «Calling … / responded in … ms» для кожного gRPC-виклику.</summary>
public sealed class GrpcClientLoggingInterceptor(ILogger<GrpcClientLoggingInterceptor> logger) : Interceptor
{
    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(TRequest request, ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var call = continuation(request, context);
        return new AsyncUnaryCall<TResponse>(Log(call.ResponseAsync, context.Method.FullName), call.ResponseHeadersAsync, call.GetStatus, call.GetTrailers, call.Dispose);
    }

    private async Task<TResponse> Log<TResponse>(Task<TResponse> responseTask, string method)
    {
        var sw = Stopwatch.StartNew();
        logger.LogInformation("Calling gRPC {GrpcMethod}", method);
        try
        {
            var response = await responseTask;
            logger.LogInformation("gRPC {GrpcMethod} responded in {Elapsed} ms", method, sw.ElapsedMilliseconds);
            return response;
        }
        catch (RpcException ex)
        {
            logger.LogWarning("gRPC {GrpcMethod} failed {GrpcStatus} in {Elapsed} ms", method, ex.StatusCode, sw.ElapsedMilliseconds);
            throw;
        }
    }
}
