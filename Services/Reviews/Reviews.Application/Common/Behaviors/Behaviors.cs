using System.Diagnostics;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Reviews.Application.Common.Behaviors;

/// <summary>1 — зовнішній: структуроване логування запиту й результату (Serilog через ILogger).</summary>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var name = typeof(TRequest).Name;
        logger.LogInformation("Handling {RequestName} {@Request}", name, request);
        try
        {
            var response = await next(ct);
            logger.LogInformation("Handled {RequestName}", name);
            return response;
        }
        catch (Exception ex)
        {
            // централізоване логування винятків на рівні MediatR; HTTP-статус визначає WebApi
            logger.LogWarning("{RequestName} failed: {ErrorType} {ErrorMessage}", name, ex.GetType().Name, ex.Message);
            throw;
        }
    }
}

/// <summary>2: виконує всі валідатори FluentValidation; за помилок кидає ValidationException — обробник не викликається.</summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        if (validators.Any())
        {
            var context = new ValidationContext<TRequest>(request);
            var results = await Task.WhenAll(validators.Select(v => v.ValidateAsync(context, ct)));
            var failures = results.SelectMany(r => r.Errors).Where(f => f is not null).ToList();
            if (failures.Count > 0) throw new ValidationException(failures);
        }
        return await next(ct);
    }
}

/// <summary>3 — біля обробника: час виконання (зокрема запитів до MongoDB), попередження про повільні.</summary>
public sealed class PerformanceBehavior<TRequest, TResponse>(ILogger<PerformanceBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    private const int SlowThresholdMs = 500;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var response = await next(ct);
        sw.Stop();
        if (sw.ElapsedMilliseconds > SlowThresholdMs)
            logger.LogWarning("Slow request {RequestName}: {ElapsedMs} ms {@Request}", typeof(TRequest).Name, sw.ElapsedMilliseconds, request);
        else
            logger.LogDebug("{RequestName} took {ElapsedMs} ms", typeof(TRequest).Name, sw.ElapsedMilliseconds);
        return response;
    }
}
