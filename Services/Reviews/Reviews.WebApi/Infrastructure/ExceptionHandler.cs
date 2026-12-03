using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using Reviews.Domain.Exceptions;

namespace Reviews.WebApi.Infrastructure;

/// <summary>Виняток → ProblemDetails, включно з MongoDB-специфічними (DuplicateKey → 409, недоступність → 503).</summary>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetails, IHostEnvironment env, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        if (ex is FluentValidation.ValidationException validation)
        {
            http.Response.StatusCode = StatusCodes.Status400BadRequest;
            var errors = validation.Errors.GroupBy(e => e.PropertyName)
                .ToDictionary(g => string.IsNullOrEmpty(g.Key) ? "request" : g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = http, Exception = ex,
                ProblemDetails = new ValidationProblemDetails(errors) { Status = 400, Title = "Помилка валідації" }
            });
        }

        var (status, title) = ex switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Ресурс не знайдено"),
            ConflictException => (StatusCodes.Status409Conflict, "Конфлікт"),
            DomainException => (StatusCodes.Status409Conflict, "Порушення бізнес-правила"),
            MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey } => (StatusCodes.Status409Conflict, "Дублікат ключа"),
            MongoBulkWriteException bulk when bulk.WriteErrors.Any(e => e.Category == ServerErrorCategory.DuplicateKey) => (StatusCodes.Status409Conflict, "Дублікат ключа"),
            MongoConnectionException or TimeoutException => (StatusCodes.Status503ServiceUnavailable, "База даних тимчасово недоступна"),
            _ => (StatusCodes.Status500InternalServerError, "Внутрішня помилка сервера")
        };

        if (status >= 500) logger.LogError(ex, "Request {Method} {Path} failed with {Status}", http.Request.Method, http.Request.Path, status);

        http.Response.StatusCode = status;
        if (status == 503) http.Response.Headers.RetryAfter = "10";
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http, Exception = ex,
            ProblemDetails = new ProblemDetails
            {
                Status = status, Title = title,
                Detail = status < 500 ? ex.Message : env.IsDevelopment() ? ex.Message : null
            }
        });
    }
}
