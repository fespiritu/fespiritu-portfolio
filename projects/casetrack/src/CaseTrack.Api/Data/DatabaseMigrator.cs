using DbUp;

namespace CaseTrack.Api.Data;

/// <summary>
/// Applies the numbered T-SQL scripts in /database/migrations (embedded in this assembly) in name order.
/// DbUp records each script in dbo.SchemaVersions, so a script runs once per database; a new script
/// is a new migration. Creates the database first if it does not exist.
/// </summary>
public static class DatabaseMigrator
{
    public static void Migrate(string connectionString, ILogger logger)
    {
        EnsureDatabase.For.SqlDatabase(connectionString);

        var upgrader = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(typeof(DatabaseMigrator).Assembly, name => name.Contains(".Migrations.", StringComparison.Ordinal))
            .WithTransactionPerScript()
            .WithExecutionTimeout(TimeSpan.FromMinutes(5))
            .LogToNowhere()
            .Build();

        var pending = upgrader.GetScriptsToExecute().Select(s => s.Name).ToList();
        if (pending.Count == 0)
        {
            logger.LogInformation("Database is up to date.");
            return;
        }

        logger.LogInformation("Applying {Count} migration(s): {Scripts}", pending.Count, string.Join(", ", pending));
        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException($"Migration {result.ErrorScript?.Name} failed: {result.Error.Message}", result.Error);
        }

        logger.LogInformation("Database migrated.");
    }
}
