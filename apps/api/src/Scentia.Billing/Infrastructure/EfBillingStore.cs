using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scentia.Billing.Application;
using Scentia.Billing.Domain;

namespace Scentia.Billing.Infrastructure;

public sealed class EfBillingStore(BillingDb db) : IBillingStore
{
    public Task<Subscription?> GetAsync(Guid userId, CancellationToken ct) =>
        db.Subscriptions.AsNoTracking().SingleOrDefaultAsync(s => s.UserId == userId, ct);

    public async Task<ApplyOutcome> ApplyEventAsync(string eventId, string type, DateTimeOffset created, SubscriptionUpdate? update, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Events about one customer or user are applied one at a time (the lock lives until the transaction ends).
        var lockKey = update?.CustomerId ?? update?.UserId?.ToString() ?? eventId;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"billing:" + lockKey}, 0))", ct);

        if (await db.StripeEvents.AnyAsync(e => e.EventId == eventId, ct)) return ApplyOutcome.Duplicate;
        db.StripeEvents.Add(new StripeEvent { EventId = eventId, Type = type, ProcessedAt = now });

        var outcome = ApplyOutcome.Ignored;
        if (update is not null)
        {
            var row = update.CustomerId is { } c ? await db.Subscriptions.SingleOrDefaultAsync(s => s.StripeCustomerId == c, ct) : null;
            if (row is null && update.UserId is { } u) row = await db.Subscriptions.SingleOrDefaultAsync(s => s.UserId == u, ct);

            if (row is null)
            {
                if (update.UserId is { } newUser)
                {
                    row = new Subscription { UserId = newUser, LastEventAt = DateTimeOffset.MinValue };
                    db.Subscriptions.Add(row);
                }
                else
                {
                    outcome = ApplyOutcome.UnknownUser;
                }
            }

            if (row is not null)
            {
                // Already paying through one subscription and Stripe now reports a different one: never let it take over.
                if (row.StripeSubscriptionId is { } current && update.SubscriptionId is { } incoming && incoming != current
                    && PlanRules.PaidPlan(row, now) is not null)
                {
                    outcome = ApplyOutcome.ExtraSubscription;
                }
                else if (row.LastEventAt > created)
                {
                    outcome = ApplyOutcome.Stale;
                }
                else
                {
                    row.LastEventAt = created;
                    row.UpdatedAt = now;
                    row.StripeCustomerId = update.CustomerId ?? row.StripeCustomerId;
                    row.StripeSubscriptionId = update.SubscriptionId ?? row.StripeSubscriptionId;
                    row.PlanCode = update.PlanCode ?? row.PlanCode;
                    row.Status = update.Status ?? row.Status;
                    row.CurrentPeriodEnd = update.PeriodEnd ?? row.CurrentPeriodEnd;
                    row.CancelAtPeriodEnd = update.CancelAtPeriodEnd ?? row.CancelAtPeriodEnd;
                    row.CheckoutStartedAt = null; // Stripe has spoken: the open checkout (if any) is over
                    outcome = ApplyOutcome.Applied;
                }
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return ApplyOutcome.Duplicate;
        }

        return outcome;
    }

    public async Task<CheckoutLock> TryBeginCheckoutAsync(Guid userId, DateTimeOffset now, TimeSpan window, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"checkout:" + userId}, 0))", ct);

        var row = await db.Subscriptions.SingleOrDefaultAsync(s => s.UserId == userId, ct);
        if (PlanRules.PaidPlan(row, now) is not null) return CheckoutLock.AlreadySubscribed;
        if (row?.CheckoutStartedAt is { } started && now - started < window) return CheckoutLock.InProgress;

        if (row is null)
        {
            row = new Subscription { UserId = userId, LastEventAt = DateTimeOffset.MinValue, UpdatedAt = now };
            db.Subscriptions.Add(row);
        }

        row.CheckoutStartedAt = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return CheckoutLock.Taken;
    }

    public async Task ReleaseCheckoutAsync(Guid userId, CancellationToken ct) =>
        await db.Subscriptions.Where(s => s.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.CheckoutStartedAt, (DateTimeOffset?)null), ct);

    public async Task DeleteUserAsync(Guid userId, CancellationToken ct) =>
        await db.Subscriptions.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
}
