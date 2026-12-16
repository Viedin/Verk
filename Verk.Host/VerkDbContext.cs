using Verk.Host.Features.Credentials;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Reports;
using Verk.Host.Features.Runs;
using Verk.Host.Features.Settings;
using Verk.Host.Features.Tokens;
using Verk.Host.Features.Variables;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host;

public sealed class VerkDbContext(DbContextOptions<VerkDbContext> options) : DbContext(options)
{
    public DbSet<Credential> Credentials => Set<Credential>();

    public DbSet<Variable> Variables => Set<Variable>();

    public DbSet<JobVersion> JobVersions => Set<JobVersion>();

    public DbSet<JobState> JobStates => Set<JobState>();

    public DbSet<AppDatabase> AppDatabases => Set<AppDatabase>();

    public DbSet<Run> Runs => Set<Run>();

    public DbSet<RunOutput> RunOutputs => Set<RunOutput>();

    public DbSet<RunReport> RunReports => Set<RunReport>();

    public DbSet<DashboardDesk> DashboardDesks => Set<DashboardDesk>();

    public DbSet<DashboardPin> DashboardPins => Set<DashboardPin>();

    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();

    public DbSet<EmailSettings> EmailSettings => Set<EmailSettings>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<Enum>().HaveConversion<string>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RunOutput>()
            .HasOne<Run>()
            .WithOne()
            .HasForeignKey<RunOutput>(output => output.RunId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RunReport>()
            .HasOne<Run>()
            .WithOne()
            .HasForeignKey<RunReport>(report => report.RunId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
