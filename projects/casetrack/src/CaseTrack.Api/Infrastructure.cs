using System.Text.RegularExpressions;
using CaseTrack.Api.Data;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CaseTrack.Api;

internal static partial class Validation
{
    private static readonly HashSet<string> Sorts = ["SubmittedOn", "CaseNumber", "Applicant", "Program", "Office", "Status", "DaysOpen"];

    public static Dictionary<string, string[]> Search(SearchRequest q)
    {
        var e = new Dictionary<string, string[]>();
        if (q.Search is { Length: > 50 }) e["search"] = ["Search text can be at most 50 characters."];
        if (q.Office is { Length: > 0 } o && !OfficeCode().IsMatch(o)) e["office"] = ["Office must be a 3-letter office code."];
        if (q.Sort is { Length: > 0 } s && !Sorts.Contains(s)) e["sort"] = [$"Sort must be one of: {string.Join(", ", Sorts)}."];
        if (q.Page is < 1) e["page"] = ["Page must be 1 or more."];
        if (q.PageSize is < 1 or > 100) e["pageSize"] = ["Page size must be between 1 and 100."];
        if (q.SubmittedFrom > q.SubmittedTo) e["submittedFrom"] = ["The start date must be on or before the end date."];
        return e;
    }

    public static Dictionary<string, string[]> StatusChange(StatusChange c)
    {
        var e = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(c.ToStatus)) e["toStatus"] = ["Choose the new status."];
        if (c.Note is { Length: > 500 }) e["note"] = ["The note can be at most 500 characters."];
        if (string.IsNullOrWhiteSpace(c.RowVersion) || !IsBase64(c.RowVersion)) e["rowVersion"] = ["Reload the application and try again."];
        return e;
    }

    /// <summary>Allow-list every report parameter before it reaches the database or the report server.</summary>
    public static (string Office, DateOnly From, DateOnly To, Dictionary<string, string[]> Errors) ReportParameters(
        string? office, DateOnly? from, DateOnly? to)
    {
        var e = new Dictionary<string, string[]>();
        var o = string.IsNullOrWhiteSpace(office) ? "ALL" : office.Trim().ToUpperInvariant();
        if (o != "ALL" && !OfficeCode().IsMatch(o)) e["office"] = ["Office must be ALL or a 3-letter office code."];
        var t = to ?? DateOnly.FromDateTime(DateTime.Today);
        var f = from ?? t.AddDays(-90);
        if (f > t) e["from"] = ["The start date must be on or before the end date."];
        if (t.DayNumber - f.DayNumber > 366) e["to"] = ["The date range can be at most one year."];
        return (o, f, t, e);
    }

    /// <summary>Who made the change. Demo identity from a header; a real deployment uses the signed-in user.</summary>
    public static string Caseworker(HttpContext http)
    {
        var name = http.Request.Headers["X-Caseworker"].ToString().Trim();
        return name.Length is > 0 and <= 120 && SafeName().IsMatch(name) ? name : "demo-caseworker";
    }

    private static bool IsBase64(string s) => Convert.TryFromBase64String(s, new byte[s.Length], out _);

    [GeneratedRegex("^[A-Za-z]{3}$")]
    private static partial Regex OfficeCode();

    [GeneratedRegex(@"^[\p{L}\p{N} .@'_-]+$")]
    private static partial Regex SafeName();
}

/// <summary>Maps the stored procedures' THROW numbers (50000-59999) to RFC 9457 problem details.</summary>
internal sealed class SqlProblemHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        if (exception is not SqlException { Number: >= 50000 and < 60000 } sql)
        {
            return false;
        }

        var (status, title) = sql.Number switch
        {
            50001 => (StatusCodes.Status409Conflict, "Status change not allowed"),
            50002 => (StatusCodes.Status409Conflict, "Changed by someone else"),
            50003 => (StatusCodes.Status422UnprocessableEntity, "A note is required"),
            50004 => (StatusCodes.Status404NotFound, "Not found"),
            _ => (StatusCodes.Status400BadRequest, "Invalid request"),
        };

        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = status, Title = title, Detail = sql.Message },
        });
    }
}

internal sealed class SqlHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            await using var db = new SqlConnection(configuration.GetConnectionString("CaseTrack"));
            await db.OpenAsync(ct);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("SQL Server unreachable", ex);
        }
    }
}

internal static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        await next();
    });
}
