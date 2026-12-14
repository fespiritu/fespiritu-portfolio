using System.Text.RegularExpressions;
using AppSec.Application.Common;
using AppSec.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace AppSec.Api;

/// <summary>
/// Turns known exceptions into RFC 9457 problem responses. Unknown exceptions return a generic
/// 500 with a trace id and no internals, so stack traces never reach a client.
/// </summary>
public sealed class ProblemExceptionHandler(IProblemDetailsService problems, ILogger<ProblemExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            NotFoundException e => (StatusCodes.Status404NotFound, "Not found", e.Message),
            ValidationException e => (StatusCodes.Status400BadRequest, "Invalid request", e.Message),
            InvalidTransitionException e => (StatusCodes.Status409Conflict, "Status change not allowed", e.Message),
            DomainException e => (StatusCodes.Status422UnprocessableEntity, "Business rule not met", e.Message),
            BadHttpRequestException e => (StatusCodes.Status400BadRequest, "Invalid request", e.Message),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error", "The error was logged. Quote the trace id when reporting it."),
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", http.Request.Method, http.Request.Path);
        }

        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        if (exception is ValidationException { Errors: var errors } && errors.Any())
        {
            problem.Extensions["errors"] = errors
                .GroupBy(e => string.IsNullOrEmpty(e.PropertyName) ? "request" : JsonName(e.PropertyName))
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            problem.Detail = "One or more fields need attention.";
        }

        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem, Exception = exception });
    }

    private static string JsonName(string property) => char.ToLowerInvariant(property[0]) + property[1..];
}

/// <summary>
/// Demo identity: the analyst's name comes from a header the UI sends, for the audit trail.
/// A real deployment replaces this with the authenticated user (Entra ID / OIDC claims).
/// </summary>
public sealed partial class HeaderCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string HeaderName = "X-Analyst";
    private const string Fallback = "analyst@demo.local";

    public string Name
    {
        get
        {
            var value = accessor.HttpContext?.Request.Headers[HeaderName].ToString();
            return !string.IsNullOrWhiteSpace(value) && value.Length <= 100 && SafeName().IsMatch(value) ? value : Fallback;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9._@\- ]+$")]
    private static partial Regex SafeName();
}

public static class SecurityHeaders
{
    /// <summary>Baseline headers for a JSON API. The Angular host sets its own CSP for the UI.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        h["Cache-Control"] = "no-store";
        await next();
    });
}
