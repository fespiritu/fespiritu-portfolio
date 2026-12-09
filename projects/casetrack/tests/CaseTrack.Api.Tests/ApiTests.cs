using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CaseTrack.Api.Tests;

[Collection("api")]
public sealed partial class ApiTests(CaseTrackApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Ready_probe_reaches_the_database()
    {
        var response = await _client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Lookups_come_from_the_reference_data_migration()
    {
        var lookups = await _client.GetFromJsonAsync<JsonElement>("/api/lookups");
        Assert.Equal(6, lookups.GetProperty("offices").GetArrayLength());
        Assert.Equal(4, lookups.GetProperty("programs").GetArrayLength());
        Assert.Equal(6, lookups.GetProperty("statuses").GetArrayLength());
    }

    [Fact]
    public async Task Search_filters_by_office_and_status_and_pages()
    {
        var result = await _client.GetFromJsonAsync<JsonElement>("/api/applications?office=HBR&status=InReview&pageSize=25&page=2");
        var items = result.GetProperty("items").EnumerateArray().ToList();

        Assert.True(result.GetProperty("totalCount").GetInt32() > 25);
        Assert.Equal(25, items.Count);
        Assert.All(items, i =>
        {
            Assert.Equal("HBR", i.GetProperty("officeCode").GetString());
            Assert.Equal("InReview", i.GetProperty("statusCode").GetString());
        });
    }

    [Fact]
    public async Task Search_sorts_by_an_allowed_column()
    {
        var result = await _client.GetFromJsonAsync<JsonElement>("/api/applications?sort=SubmittedOn&descending=false&pageSize=50");
        var dates = result.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("submittedOn").GetString()!).ToList();
        Assert.Equal(dates.Order(StringComparer.Ordinal), dates);
    }

    [Theory]
    [InlineData("sort=Name;DROP TABLE app.Application")]
    [InlineData("office=TOOLONG")]
    [InlineData("pageSize=5000")]
    public async Task Search_rejects_input_outside_the_allow_list(string query)
    {
        var response = await _client.GetAsync($"/api/applications?{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Detail_masks_pii_even_though_the_test_login_is_sysadmin()
    {
        var id = await FindApplicationAsync("InReview", 0);
        var detail = await _client.GetFromJsonAsync<JsonElement>($"/api/applications/{id}");

        Assert.Matches(MaskedSsn(), detail.GetProperty("ssn").GetString()!);
        Assert.NotEmpty(detail.GetProperty("rowVersion").GetString()!);
        Assert.NotEmpty(detail.GetProperty("history").EnumerateArray());
    }

    [Fact]
    public async Task Unknown_application_is_404()
    {
        var response = await _client.GetAsync("/api/applications/999999999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Status_change_is_audited_and_a_stale_row_version_is_a_conflict()
    {
        var id = await FindApplicationAsync("InReview", 1);
        var before = await _client.GetFromJsonAsync<JsonElement>($"/api/applications/{id}");
        var rowVersion = before.GetProperty("rowVersion").GetString();

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/applications/{id}/status")
        {
            Content = JsonContent.Create(new { toStatus = "Approved", rowVersion }),
        };
        request.Headers.Add("X-Caseworker", "Test Caseworker");
        var ok = await _client.SendAsync(request);
        ok.EnsureSuccessStatusCode();
        var after = await ok.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("Approved", after.GetProperty("statusCode").GetString());
        var last = after.GetProperty("history").EnumerateArray().Last();
        Assert.Equal("Test Caseworker", last.GetProperty("changedBy").GetString());
        Assert.NotEqual(rowVersion, after.GetProperty("rowVersion").GetString());

        // Same row version again: someone else (we) changed it since.
        var stale = await _client.PutAsJsonAsync($"/api/applications/{id}/status", new { toStatus = "Denied", note = "Reason long enough", rowVersion });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task Transition_not_in_the_workflow_is_a_conflict()
    {
        var id = await FindApplicationAsync("InReview", 2);
        var detail = await _client.GetFromJsonAsync<JsonElement>($"/api/applications/{id}");

        var response = await _client.PutAsJsonAsync($"/api/applications/{id}/status",
            new { toStatus = "Submitted", rowVersion = detail.GetProperty("rowVersion").GetString() });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Denial_without_a_reason_is_unprocessable()
    {
        var id = await FindApplicationAsync("InReview", 3);
        var detail = await _client.GetFromJsonAsync<JsonElement>($"/api/applications/{id}");

        var response = await _client.PutAsJsonAsync($"/api/applications/{id}/status",
            new { toStatus = "Denied", note = "short", rowVersion = detail.GetProperty("rowVersion").GetString() });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Case_aging_report_totals_match_the_applications_table()
    {
        var to = DateOnly.FromDateTime(DateTime.Today);
        var from = to.AddDays(-90);
        var rows = await _client.GetFromJsonAsync<JsonElement>($"/api/reports/case-aging?office=ALL&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        var received = rows.EnumerateArray().Sum(r => r.GetProperty("received").GetInt32());

        var search = await _client.GetFromJsonAsync<JsonElement>($"/api/applications?submittedFrom={from:yyyy-MM-dd}&submittedTo={to:yyyy-MM-dd}&pageSize=1");
        Assert.Equal(search.GetProperty("totalCount").GetInt32(), received);
        Assert.All(rows.EnumerateArray(), r =>
        {
            var open = r.GetProperty("openCount").GetInt32();
            var buckets = new[] { "open_0_15", "open_16_30", "open_31_45", "open_46_60", "open_Over60" }
                .Sum(b => r.GetProperty(b).GetInt32());
            Assert.Equal(open, buckets);
        });
    }

    [Fact]
    public async Task Case_aging_rejects_a_range_over_one_year()
    {
        var response = await _client.GetAsync("/api/reports/case-aging?from=2024-01-01&to=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Pdf_report_says_when_no_report_server_is_configured()
    {
        var response = await _client.GetAsync("/api/reports/case-aging.pdf");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await _client.GetAsync("/api/lookups");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    private async Task<int> FindApplicationAsync(string status, int index)
    {
        // Each mutating test takes a different application, so tests in the shared database don't collide.
        var result = await _client.GetFromJsonAsync<JsonElement>($"/api/applications?status={status}&office=NRV&sort=CaseNumber&pageSize=10");
        return result.GetProperty("items")[index].GetProperty("applicationId").GetInt32();
    }

    [GeneratedRegex(@"^XXX-XX-\d{4}$")]
    private static partial Regex MaskedSsn();
}
