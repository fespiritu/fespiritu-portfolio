using AppSec.Application.Common;
using AppSec.Domain;
using AppSec.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppSec.Infrastructure.Persistence;

public sealed class AppSecDbContext(DbContextOptions<AppSecDbContext> options) : DbContext(options), IAppSecDbContext
{
    public DbSet<Finding> Findings => Set<Finding>();
    public DbSet<BusinessApplication> Applications => Set<BusinessApplication>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Scanner> Scanners => Set<Scanner>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Team>(e =>
        {
            e.ToTable("Teams");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Contact).HasMaxLength(200);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<BusinessApplication>(e =>
        {
            e.ToTable("Applications");
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasOne(x => x.OwningTeam).WithMany().HasForeignKey(x => x.OwningTeamId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Scanner>(e =>
        {
            e.ToTable("Scanners", t => t.HasCheckConstraint("CK_Scanners_Type", "[Type] BETWEEN 0 AND 3"));
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<Finding>(ConfigureFinding);

        b.Entity<FindingSource>(e =>
        {
            e.ToTable("FindingSources");
            e.Property(x => x.RuleId).HasMaxLength(200);
            e.Property(x => x.Location).HasMaxLength(500);
            e.HasOne(x => x.Scanner).WithMany().HasForeignKey(x => x.ScannerId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.ScannerId, x.FindingId });
        });

        b.Entity<FindingStatusHistory>(e =>
        {
            e.ToTable("FindingStatusHistory", t =>
            {
                t.HasCheckConstraint("CK_History_To", "[ToStatus] BETWEEN 0 AND 5");
                t.HasCheckConstraint("CK_History_From", "[FromStatus] IS NULL OR [FromStatus] BETWEEN 0 AND 5");
            });
            e.Property(x => x.Actor).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(2000);
            e.HasIndex(x => new { x.FindingId, x.At });
        });
    }

    private static void ConfigureFinding(EntityTypeBuilder<Finding> e)
    {
        e.ToTable("Findings", t =>
        {
            t.HasCheckConstraint("CK_Findings_Cvss", "[CvssScore] BETWEEN 0.0 AND 10.0");
            t.HasCheckConstraint("CK_Findings_PriorityScore", "[PriorityScore] BETWEEN 0.0 AND 100.0");
            t.HasCheckConstraint("CK_Findings_Status", "[Status] BETWEEN 0 AND 5");
            t.HasCheckConstraint("CK_Findings_Severity", "[Severity] BETWEEN 0 AND 4");
            t.HasCheckConstraint("CK_Findings_Priority", "[Priority] BETWEEN 0 AND 4");
            // A closed finding always records when; an open one never does.
            t.HasCheckConstraint("CK_Findings_ClosedAt", "([Status] = 5 AND [ClosedAt] IS NOT NULL) OR ([Status] <> 5 AND [ClosedAt] IS NULL)");
        });

        e.Ignore(x => x.Key);
        e.Ignore(x => x.RiskInputs);

        e.Property(x => x.Title).HasMaxLength(300);
        e.Property(x => x.RuleId).HasMaxLength(200);
        e.Property(x => x.Owasp2021).HasMaxLength(80);
        e.Property(x => x.Owasp2025).HasMaxLength(80);
        e.Property(x => x.CvssScore).HasPrecision(3, 1);
        e.Property(x => x.CvssVector).HasMaxLength(200);
        e.Property(x => x.PriorityScore).HasPrecision(4, 1);
        e.Property(x => x.Location).HasMaxLength(500);
        e.Property(x => x.Fingerprint).HasMaxLength(32).IsFixedLength().IsUnicode(false);
        e.Property(x => x.TicketId).HasMaxLength(50);

        e.HasOne(x => x.Application).WithMany().HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.AssignedTeam).WithMany().HasForeignKey(x => x.AssignedTeamId).OnDelete(DeleteBehavior.Restrict);

        e.HasMany(x => x.Sources).WithOne().HasForeignKey(x => x.FindingId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.History).WithOne().HasForeignKey(x => x.FindingId).OnDelete(DeleteBehavior.Cascade);
        e.Navigation(x => x.Sources).UsePropertyAccessMode(PropertyAccessMode.Field);
        e.Navigation(x => x.History).UsePropertyAccessMode(PropertyAccessMode.Field);

        // One finding per problem per application: the de-duplication rule, enforced by the database too.
        e.HasIndex(x => new { x.ApplicationId, x.Fingerprint }).IsUnique();

        // The default list view: open work ordered by priority.
        e.HasIndex(x => new { x.Status, x.PriorityScore })
            .IncludeProperties(x => new { x.Title, x.ApplicationId, x.Severity, x.Priority, x.CvssScore, x.FirstSeen });
    }
}
