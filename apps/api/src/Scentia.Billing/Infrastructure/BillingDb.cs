using Microsoft.EntityFrameworkCore;
using Scentia.Billing.Domain;

namespace Scentia.Billing.Infrastructure;

/// <summary>Database context of the Billing module. Owns the <c>billing</c> schema only.</summary>
public sealed class BillingDb(DbContextOptions<BillingDb> options) : DbContext(options)
{
    public const string Schema = "billing";

    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<StripeEvent> StripeEvents => Set<StripeEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);

        builder.Entity<Subscription>(s =>
        {
            s.ToTable("subscriptions");
            s.HasKey(x => x.UserId);
            s.Property(x => x.PlanCode).HasMaxLength(16).IsRequired();
            s.Property(x => x.Status).HasMaxLength(32).IsRequired();
            s.Property(x => x.StripeCustomerId).HasMaxLength(64);
            s.Property(x => x.StripeSubscriptionId).HasMaxLength(64);
            s.HasIndex(x => x.StripeCustomerId).IsUnique();
        });

        builder.Entity<StripeEvent>(e =>
        {
            e.ToTable("stripe_events");
            e.HasKey(x => x.EventId);
            e.Property(x => x.EventId).HasMaxLength(100);
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
        });
    }
}
