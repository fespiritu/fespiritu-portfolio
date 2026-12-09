using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;

namespace CaseTrack.Api.Tests;

/// <summary>
/// Runs the real API against a throwaway SQL Server database: created and migrated by the same
/// DbUp migrations a developer runs (including the 200,000-row synthetic seed, about a minute),
/// shared by every test in the "api" collection, and dropped at the end.
/// Server: CASETRACK_TEST_SQL environment variable, default the local default instance (".").
/// </summary>
public sealed class CaseTrackApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly string SqlServer =
        Environment.GetEnvironmentVariable("CASETRACK_TEST_SQL") ?? ".";

    public string DatabaseName { get; } = $"CaseTrack_Test_{Guid.NewGuid():N}"[..27];

    private string ConnectionString(string database) =>
        $"Server={SqlServer};Database={database};Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:CaseTrack", ConnectionString(DatabaseName));
        builder.UseSetting("Database:Migrate", "true");
        builder.UseSetting("ReportServer:ReportServerUrl", "");
    }

    public Task InitializeAsync()
    {
        CreateClient().Dispose(); // the first client starts the host, which applies the migrations
        return Task.CompletedTask;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(ConnectionString("master"));
        await master.OpenAsync();
        await using var drop = master.CreateCommand();
        drop.CommandText = $"""
            IF DB_ID(N'{DatabaseName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{DatabaseName}];
            END
            """;
        await drop.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<CaseTrackApiFactory>;
