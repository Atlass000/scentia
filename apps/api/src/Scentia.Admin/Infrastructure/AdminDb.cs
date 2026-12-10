using Microsoft.EntityFrameworkCore;
using Scentia.Admin.Domain;
using Scentia.Contracts;

namespace Scentia.Admin.Infrastructure;

/// <summary>Database context of the Admin module. Owns the <c>admin</c> schema only (the audit trail).</summary>
public sealed class AdminDb(DbContextOptions<AdminDb> options) : DbContext(options), IModuleHealth
{
    public const string Schema = "admin";

    public DbSet<AdminAction> Actions => Set<AdminAction>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        builder.Entity<AdminAction>(a =>
        {
            a.ToTable("actions");
            a.HasKey(x => x.Id);
            a.Property(x => x.Action).HasMaxLength(64).IsRequired();
            a.Property(x => x.TargetType).HasMaxLength(32).IsRequired();
            a.Property(x => x.TargetId).HasMaxLength(200).IsRequired();
            a.Property(x => x.Detail).HasMaxLength(2000);
            a.HasIndex(x => x.At);
        });
    }

    public async Task<ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("admin", this, ct);
}
