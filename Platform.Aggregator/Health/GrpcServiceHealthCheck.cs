using Grpc.Core;
using Grpc.Health.V1;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Platform.Aggregator.Health;

/// <summary>Readiness залежності Aggregator через gRPC Health Checking Protocol (дедлайн 2 с; RpcException → статус реєстрації).</summary>
public sealed class GrpcServiceHealthCheck(GrpcClientFactory factory, string clientName) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var client = factory.CreateClient<Grpc.Health.V1.Health.HealthClient>(clientName);
        try
        {
            var reply = await client.CheckAsync(new HealthCheckRequest(), deadline: DateTime.UtcNow.AddSeconds(2), cancellationToken: ct);
            return reply.Status == HealthCheckResponse.Types.ServingStatus.Serving
                ? HealthCheckResult.Healthy($"{clientName}: SERVING")
                : new HealthCheckResult(context.Registration.FailureStatus, $"{clientName}: {reply.Status}");
        }
        catch (RpcException ex)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, $"{clientName}: {ex.StatusCode}", ex);
        }
    }
}
