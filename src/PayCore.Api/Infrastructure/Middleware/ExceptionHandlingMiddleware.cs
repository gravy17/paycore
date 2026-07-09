using System.Diagnostics;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PayCore.Api.Infrastructure.Exceptions;

namespace PayCore.Api.Infrastructure.Middleware;

/// <summary>
/// Single catch-all for all unhandled exceptions.
/// Controllers only handle the happy path — all exceptions propagate here.
/// Always returns RFC 7807 Problem Details.
/// </summary>
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private const string BaseErrorUrl = "https://paycore.api/errors";

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException)
        {
            // Client disconnected — log at debug, no error response needed
            _logger.LogDebug("Request cancelled: {Path}", context.Request.Path);
            context.Response.StatusCode = 499;
        }
        catch (ValidationException ex)
        {
            _logger.LogWarning("Validation failed for {Path}: {Errors}",
                context.Request.Path,
                string.Join(", ", ex.Errors.Select(e => e.ErrorMessage)));

            await WriteProblemAsync(context, 422, "validation-error", "Validation Error",
                "One or more validation errors occurred.",
                errors: ex.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(e => e.ErrorMessage).ToArray()));
        }
        catch (PayCoreException ex)
        {
            _logger.LogWarning("{ExceptionType}: {Message} | Path: {Path}",
                ex.GetType().Name, ex.Message, context.Request.Path);

            await WriteProblemAsync(context, ex.StatusCode, ex.ErrorType, ex.Title, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception at {Path}", context.Request.Path);

            await WriteProblemAsync(context, 500, "internal-server-error",
                "Internal Server Error",
                "An unexpected error occurred. Please try again later.");
        }
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int status,
        string errorType,
        string title,
        string detail,
        Dictionary<string, string[]>? errors = null)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        var problem = new
        {
            type = $"{BaseErrorUrl}/{errorType}",
            title,
            status,
            detail,
            instance = context.Request.Path.ToString(),
            traceId = Activity.Current?.Id ?? context.TraceIdentifier,
            errors  // null for non-validation errors — omitted from JSON
        };

        var json = JsonSerializer.Serialize(problem, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });

        await context.Response.WriteAsync(json);
    }
}
