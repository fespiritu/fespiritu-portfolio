using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;

namespace AppSec.Api.Tests;

/// <summary>
/// Runs the real API (all middleware, MediatR pipeline, EF Core, the Dapper stored proc) against a
/// throwaway SQL Server database: migrated and seeded on start, dropped at the end.
/// Server: APPSEC_TEST_SQL environment variable, default the local default instance (".").
/// </summary>
public sealed class AppSecApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly string SqlServer =
        Environment.GetEnvironmentVariable("APPSEC_TEST_SQL") ?? ".";

    public string DatabaseName { get; } = $"AppSec_Test_{Guid.NewGuid():N}"[..24];

    public string ConnectionString =>
        $"Server={SqlServer};Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:AppSec", ConnectionString);
        builder.UseSetting("Database:MigrateAndSeed", "true");
    }

    public Task InitializeAsync()
    {
        CreateClient().Dispose(); // the first client starts the host, which migrates and seeds
        return Task.CompletedTask;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(
            $"Server={SqlServer};Database=master;Trusted_Connection=True;TrustServerCertificate=True");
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
