using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;

namespace AppSec.Api.Tests;

public sealed class ApiTests(AppSecApiFactory factory) : IClassFixture<AppSecApiFactory>
{
    private readonly HttpClient _http = CreateClient(factory);

    private static HttpClient CreateClient(AppSecApiFactory f)
    {
        var c = f.CreateClient();
        c.DefaultRequestHeaders.Add("X-Analyst", "tester@example.test");
        return c;
    }

    // ---------- SARIF import: the full life of a finding ----------

    [Fact]
    public async Task Import_creates_merges_verifies_closure_and_reopens()
    {
        var appId = await AppId("Portfolio Repository");
        const string tool = "LifecycleSAST";
        var sqli = new Sarif.Hit("sql-concat", 89, "src/Data/Search.cs", 15, "new SqlCommand(sql + term, conn)");
        var xss = new Sarif.Hit("raw-html", 79, @"src\Web\Notice.cshtml", 8, "@Html.Raw(Model.Body)");

        // 1. First scan: two new findings.
        var first = await Import(appId, Sarif.Build(tool, sqli, xss));
        Assert.Equal(2, (int)first["created"]!);

        // 2. Same scan again: merged, never duplicated.
        var again = await Import(appId, Sarif.Build(tool, sqli, xss));
        Assert.Equal(0, (int)again["created"]!);
        Assert.Equal(2, (int)again["merged"]!);
        var ids = await FindingIds(appId, "src/Data/Search.cs", "src/Web/Notice.cshtml");
        Assert.Equal(2, ids.Count);

        // 3. Triage the SQL injection into remediation.
        var id = ids["src/Data/Search.cs"];
        var teamId = (int)(await Get("/api/lookups"))["teams"]![0]!["id"]!;
        await Post($"/api/findings/{id}/validate", new { note = "Reproduced with a quote in the search box." });
        await Post($"/api/findings/{id}/assign", new { teamId });
        await Post($"/api/findings/{id}/start-remediation", new { note = "Fix in sprint 42." });

        // 4. Rescan without it: closed, with the rescan as evidence.
        var rescan = await Import(appId, Sarif.Build(tool, xss));
        Assert.Equal(1, (int)rescan["verifiedClosed"]!);
        var closed = await Get($"/api/findings/{id}");
        Assert.Equal("Closed", (string)closed["summary"]!["status"]!);
        Assert.Contains("no longer reports", closed["history"]!.AsArray().Last()!["note"]!.ToString());

        // 5. It comes back in a later scan: reopened, because the fix did not hold.
        var regression = await Import(appId, Sarif.Build(tool, sqli, xss));
        Assert.Equal(1, (int)regression["reopened"]!);
        var reopened = await Get($"/api/findings/{id}");
        Assert.NotEqual("Closed", (string)reopened["summary"]!["status"]!);
    }

    [Fact]
    public async Task Import_rejects_a_file_that_is_not_sarif()
    {
        var appId = await AppId("Portfolio Repository");
        var response = await Upload(appId, """{ "hello": "world" }""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    // ---------- Error contracts (RFC 9457 problem details) ----------

    [Fact]
    public async Task Unknown_finding_is_404()
    {
        var response = await _http.GetAsync("/api/findings/987654");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_status_move_is_409_and_lists_the_allowed_moves()
    {
        var id = await AnyFindingWithStatus("New");
        var response = await _http.PostAsJsonAsync($"/api/findings/{id}/close", new { method = "Manual", evidence = "Looks fixed to me, closing it." });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadAsStringAsync();
        Assert.Contains("Validated", problem);
        Assert.Contains("FalsePositive", problem);
    }

    [Fact]
    public async Task False_positive_without_a_real_justification_is_400()
    {
        var id = await AnyFindingWithStatus("New");
        var response = await _http.PostAsJsonAsync($"/api/findings/{id}/false-positive", new { justification = "not real" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("justification", (await response.Content.ReadAsStringAsync()), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("New", (string)(await Get($"/api/findings/{id}"))["summary"]!["status"]!);
    }

    // ---------- The dashboard stored procedure, checked against hand-written SQL ----------

    [Fact]
    public async Task Dashboard_figures_match_a_direct_count_of_the_table()
    {
        var dashboard = await Get("/api/dashboard");

        await using var sql = new SqlConnection(factory.ConnectionString);
        await sql.OpenAsync();
        async Task<int> Count(string where)
        {
            await using var cmd = sql.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM dbo.Findings WHERE {where}";
            return (int)(await cmd.ExecuteScalarAsync())!;
        }

        const string open = "Status <> 2 AND Status <> 5"; // not FalsePositive, not Closed
        Assert.Equal(await Count("1 = 1"), (int)dashboard["totalFindings"]!);
        Assert.Equal(await Count(open), (int)dashboard["openFindings"]!);
        Assert.Equal(await Count($"Priority = 4 AND {open}"), (int)dashboard["criticalFindings"]!);
        Assert.Equal(await Count("Status = 2"), (int)dashboard["falsePositives"]!);

        var byStatusTotal = dashboard["byStatus"]!.AsArray().Sum(r => (int)r!["count"]!);
        Assert.Equal((int)dashboard["totalFindings"]!, byStatusTotal);
    }

    // ---------- Security headers ----------

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await _http.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
    }

    // ---------- helpers ----------

    private async Task<JsonNode> Get(string url)
    {
        var response = await _http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    private async Task Post(string url, object body)
    {
        var response = await _http.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private async Task<int> AppId(string name) =>
        (int)(await Get("/api/lookups"))["applications"]!.AsArray().Single(a => (string)a!["name"]! == name)!["id"]!;

    private async Task<int> AnyFindingWithStatus(string status) =>
        (int)(await Get($"/api/findings?status={status}&pageSize=1"))["items"]![0]!["id"]!;

    private Task<HttpResponseMessage> Upload(int appId, string sarif)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(sarif, Encoding.UTF8, "application/json"), "file", "scan.sarif" },
        };
        return _http.PostAsync($"/api/imports/sarif?applicationId={appId}", form);
    }

    private async Task<JsonNode> Import(int appId, string sarif)
    {
        var response = await Upload(appId, sarif);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonNode.Parse(body)!;
    }

    /// <summary>Finding id per location for the given paths (location is "path:line").</summary>
    private async Task<Dictionary<string, int>> FindingIds(int appId, params string[] paths)
    {
        var list = await Get($"/api/findings?applicationId={appId}&openOnly=false&pageSize=100");
        var result = new Dictionary<string, int>();
        foreach (var item in list["items"]!.AsArray())
        {
            var detail = await Get($"/api/findings/{(int)item!["id"]!}");
            var location = (string)detail["location"]!;
            var path = paths.SingleOrDefault(p => location.StartsWith(p, StringComparison.Ordinal));
            if (path is not null)
            {
                Assert.False(result.ContainsKey(path), $"Duplicate finding for {path}");
                result[path] = (int)item["id"]!;
            }
        }

        return result;
    }
}
