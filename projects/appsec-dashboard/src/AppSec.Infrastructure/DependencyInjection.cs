using AppSec.Application.Common;
using AppSec.Infrastructure.Persistence;
using AppSec.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AppSec.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("AppSec")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:AppSec is not set. Use user-secrets or the ConnectionStrings__AppSec environment variable.");

        services.AddDbContext<AppSecDbContext>(o => o.UseSqlServer(connectionString, sql =>
        {
            sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
            sql.EnableRetryOnFailure(3);
            sql.CommandTimeout(30);
        }));

        services.AddScoped<IAppSecDbContext>(sp => sp.GetRequiredService<AppSecDbContext>());
        services.AddScoped<IDashboardMetricsReader, DashboardMetricsReader>();
        services.AddScoped<DataSeeder>();
        services.AddHealthChecks().AddDbContextCheck<AppSecDbContext>("sql", tags: ["ready"]);
        return services;
    }
}
