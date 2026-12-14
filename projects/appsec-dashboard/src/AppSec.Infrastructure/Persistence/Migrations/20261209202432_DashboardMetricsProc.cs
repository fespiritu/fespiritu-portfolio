using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppSec.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Creates dbo.usp_Dashboard_Metrics from Persistence/Sql/usp_Dashboard_Metrics.sql.
    /// The .sql file is the source of truth (readable, diffable); it is embedded in the assembly.
    /// </summary>
    public partial class DashboardMetricsProc : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(SqlScripts.Read("usp_Dashboard_Metrics.sql"));

        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_Dashboard_Metrics;");
    }
}
