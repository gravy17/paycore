using System.Diagnostics;
using System.Text.Json;

namespace PayCore.Api.Infrastructure.Auth;

/// <summary>
/// Resolves the Authorization: ApiKey {key} header to an OwnerId.
/// Populates IOwnerContext for the duration of the request.
/// Returns 401 for missing or unrecognised keys.
/// POST /api/accounts is the only exempt endpoint — it's how keys are created.
/// </summary>
public class ApiKeyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ApiKeyMiddleware> _logger;

    // Endpoints that do not require authentication
    private static readonly HashSet<string> _exemptPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/api/accounts"   // POST only — checked by method below
    };

    public ApiKeyMiddleware(RequestDelegate next, ILogger<ApiKeyMiddleware> logger)
    {
        _next   = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (IsExempt(context))
        {
            await _next(context);
            return;
        }

        var rawKey = ExtractKey(context);

        if (rawKey is null)
        {
            await WriteUnauthorizedAsync(context, "Missing API key. Include 'Authorization: ApiKey {key}' in your request.");
            return;
        }

        // Resolve key → OwnerId via scoped service
        var apiKeyService = context.RequestServices.GetRequiredService<IApiKeyService>();
        var ownerId       = await apiKeyService.ResolveOwnerIdAsync(rawKey);

        if (ownerId is null)
        {
            _logger.LogWarning("Unrecognised API key attempted at {Path}", context.Request.Path);
            await WriteUnauthorizedAsync(context, "Invalid API key.");
            return;
        }

        // Populate IOwnerContext for this request
        var ownerContext = context.RequestServices.GetRequiredService<OwnerContext>();
        ownerContext.OwnerId = ownerId;

        await _next(context);
    }

    private static bool IsExempt(HttpContext context)
    {
        var path   = context.Request.Path.Value ?? string.Empty;
        var method = context.Request.Method;

        // Only POST /api/accounts is unauthenticated
        return method.Equals("POST", StringComparison.OrdinalIgnoreCase)
            && path.Equals("/api/accounts", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractKey(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.FirstOrDefault();
        if (header is null) return null;

        // Expects "ApiKey {rawKey}"
        const string scheme = "ApiKey ";
        return header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)
            ? header[scheme.Length..].Trim()
            : null;
    }

    private static async Task WriteUnauthorizedAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode  = 401;
        context.Response.ContentType = "application/problem+json";

        var problem = new
        {
            type     = "https://paycore.api/errors/unauthorized",
            title    = "Unauthorized",
            status   = 401,
            detail,
            instance = context.Request.Path.ToString(),
            traceId  = Activity.Current?.Id ?? context.TraceIdentifier
        };

        await context.Response.WriteAsync(
            JsonSerializer.Serialize(problem, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
    }
}
