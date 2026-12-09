using System.Globalization;
using Microsoft.Extensions.Options;

namespace CaseTrack.Api.Reporting;

public sealed class ReportServerOptions
{
    /// <summary>Report server web service URL, e.g. http://localhost:8081/ReportServer. Empty = not configured.</summary>
    public string? ReportServerUrl { get; set; }

    /// <summary>Catalog path of the deployed report.</summary>
    public string CaseAgingReportPath { get; set; } = "/CaseTrack/CaseAgingReport";
}

/// <summary>
/// Renders the SSRS report server-side through URL access (rs:Format=PDF) and streams the PDF back.
/// The report server is never exposed: only this API talks to it, with its own Windows identity,
/// and only for parameters the API has already validated.
/// </summary>
public sealed class ReportServerClient(HttpClient http, IOptions<ReportServerOptions> options)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ReportServerUrl);

    public async Task<byte[]> RenderCaseAgingPdfAsync(string office, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var o = options.Value;
        var url = $"{o.ReportServerUrl!.TrimEnd('/')}?{Uri.EscapeDataString(o.CaseAgingReportPath)}" +
                  "&rs:Command=Render&rs:Format=PDF" +
                  $"&OfficeCode={Uri.EscapeDataString(office)}" +
                  $"&SubmittedFrom={from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                  $"&SubmittedTo={to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

        using var response = await http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType != "application/pdf")
        {
            throw new HttpRequestException("The report server did not return a PDF.");
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }
}
