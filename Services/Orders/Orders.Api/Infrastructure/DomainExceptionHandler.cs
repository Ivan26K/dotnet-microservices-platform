using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Orders.Domain.Exceptions;

namespace Orders.Api.Infrastructure;

/// <summary>Єдиний глобальний обробник: доменні винятки → 400/404/409 у форматі ProblemDetails.</summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetails, ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Ресурс не знайдено"),
            BusinessConflictException => (StatusCodes.Status409Conflict, "Конфлікт бізнес-правил"),
            ValidationException => (StatusCodes.Status400BadRequest, "Помилка валідації"),
            _ => (StatusCodes.Status500InternalServerError, "Внутрішня помилка сервера")
        };

        if (status == 500) logger.LogError(exception, "Unhandled error. TraceId={TraceId}", http.TraceIdentifier);
        else logger.LogWarning("{Type}: {Message}. TraceId={TraceId}", exception.GetType().Name, exception.Message, http.TraceIdentifier);

        http.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                // деталі 500 не показуємо клієнту (жодних секретів у відповіді)
                Detail = status == 500 ? null : exception.Message
            }
        });
    }
}
