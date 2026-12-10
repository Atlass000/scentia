using Microsoft.EntityFrameworkCore;
using Scentia.Referrals.Domain;

namespace Scentia.Referrals.Infrastructure;

/// <summary>Database context of the Referrals module. Owns the <c>referrals</c> schema only.</summary>
public sealed class ReferralsDb(DbContextOptions<ReferralsDb> options) : DbContext(options)
{
    public const string Schema = "referrals";

    public DbSet<ReferralCode> Codes => Set<ReferralCode>();
    public DbSet<Redemption> Redemptions => Set<Redemption>();
    public DbSet<Grant> Grants => Set<Grant>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);

        builder.Entity<ReferralCode>(c =>
        {
            c.ToTable("codes");
            c.HasKey(x => x.UserId);
            c.Property(x => x.Code).HasMaxLength(ReferralRules.CodeLength).IsRequired();
            c.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<Redemption>(r =>
        {
            r.ToTable("redemptions");
            r.HasKey(x => x.RedeemerId);
            r.HasIndex(x => x.CodeUserId);
        });

        builder.Entity<Grant>(g =>
        {
            g.ToTable("grants");
            g.HasKey(x => x.UserId);
            g.Property(x => x.PlanCode).HasMaxLength(16).IsRequired();
        });
    }
}
