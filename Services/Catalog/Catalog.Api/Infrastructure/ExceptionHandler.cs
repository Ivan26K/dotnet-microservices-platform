using Catalog.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Infrastructure;

/// <summary>Глобальний обробник: виняток → ProblemDetails з коректним статусом. Логує кожен виняток один раз.</summary>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetails, IHostEnvironment env, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, title) = ex switch
        {
            EntityNotFoundException => (StatusCodes.Status404NotFound, "Ресурс не знайдено"),
            ValidationException => (StatusCodes.Status400BadRequest, "Помилка валідації"),
            ConflictException => (StatusCodes.Status409Conflict, "Конфлікт"),
            DomainException => (StatusCodes.Status409Conflict, "Порушення бізнес-правила"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Запис змінено паралельно"),
            DbUpdateException => (StatusCodes.Status409Conflict, "Конфлікт даних"),
            _ => (StatusCodes.Status500InternalServerError, "Внутрішня помилка сервера")
        };

        if (status >= 500) logger.LogError(ex, "Request {Method} {Path} failed", http.Request.Method, http.Request.Path);
        else logger.LogWarning("Request {Method} {Path} → {Status}: {Error}", http.Request.Method, http.Request.Path, status, ex.Message);

        http.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = ex,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                // безпечний опис у production; повний текст винятку — лише в Development
                Detail = status < 500 ? ex.Message : env.IsDevelopment() ? ex.ToString() : null
            }
        });
    }
}
