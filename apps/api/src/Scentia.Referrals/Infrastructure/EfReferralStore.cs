using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scentia.Referrals.Application;
using Scentia.Referrals.Domain;

namespace Scentia.Referrals.Infrastructure;

public sealed class EfReferralStore(ReferralsDb db) : IReferralStore
{
    public Task<ReferralCode?> GetCodeAsync(Guid userId, CancellationToken ct) =>
        db.Codes.AsNoTracking().SingleOrDefaultAsync(c => c.UserId == userId, ct);

    public Task<Redemption?> GetRedemptionAsync(Guid redeemerId, CancellationToken ct) =>
        db.Redemptions.AsNoTracking().SingleOrDefaultAsync(r => r.RedeemerId == redeemerId, ct);

    public Task<Grant?> GetGrantAsync(Guid userId, CancellationToken ct) =>
        db.Grants.AsNoTracking().SingleOrDefaultAsync(g => g.UserId == userId, ct);

    public async Task<ReferralCode> GetOrCreateCodeAsync(Guid userId, Func<string> newCode, DateTimeOffset now, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (await GetCodeAsync(userId, ct) is { } existing) return existing;
            var created = new ReferralCode { UserId = userId, Code = newCode(), CreatedAt = now };
            db.Codes.Add(created);
            try
            {
                await db.SaveChangesAsync(ct);
                db.Entry(created).State = EntityState.Detached;
                return created;
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Either the same user created it in parallel, or the random code collided: look again, retry with a new code.
                db.Entry(created).State = EntityState.Detached;
            }
        }

        throw new InvalidOperationException("Could not create a referral code.");
    }

    private Task LockAsync(string key, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"referrals:" + key}, 0))", ct);

    public async Task<RedeemResult> RedeemAsync(Guid redeemerId, string code, DateTimeOffset? redeemerCreatedAt, ReferralOptions options, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync("code:" + code, ct);

        var row = await db.Codes.SingleOrDefaultAsync(c => c.Code == code, ct);
        var already = await db.Redemptions.AnyAsync(r => r.RedeemerId == redeemerId, ct);
        if (ReferralRules.Check(redeemerId, redeemerCreatedAt, already, row, options.MaxUses, options.WindowDays, now) is { } reason)
        {
            return new RedeemResult(RedeemOutcome.Rejected, reason);
        }

        row!.Uses++;
        db.Redemptions.Add(new Redemption { RedeemerId = redeemerId, CodeUserId = row.UserId, RedeemedAt = now });
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return new RedeemResult(RedeemOutcome.Rejected, RedeemRejection.AlreadyRedeemed);
        }

        return new RedeemResult(RedeemOutcome.Redeemed, null);
    }

    public async Task<bool> PayOutAsync(Guid redeemerId, ReferralOptions options, DateTimeOffset now, CancellationToken ct)
    {
        // Cheap check first: almost every search comes from someone with nothing pending.
        var pending = await db.Redemptions.AsNoTracking().SingleOrDefaultAsync(r => r.RedeemerId == redeemerId, ct);
        if (pending is not { RewardedAt: null }) return false;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Locks are taken in a fixed order so two payouts that touch the same people cannot deadlock.
        foreach (var key in new[] { redeemerId, pending.CodeUserId ?? Guid.Empty }.Distinct().Order()) await LockAsync("grant:" + key, ct);

        var redemption = await db.Redemptions.SingleOrDefaultAsync(r => r.RedeemerId == redeemerId, ct);
        if (redemption is not { RewardedAt: null }) return false;
        redemption.RewardedAt = now;

        await GiveAsync(redeemerId, options.RewardDays, now, ct);
        if (redemption.CodeUserId is { } inviter && await db.Codes.SingleOrDefaultAsync(c => c.UserId == inviter, ct) is { } code)
        {
            var days = ReferralRules.InviterDays(code.RewardDaysEarned, options.RewardDays, options.InviterCapDays);
            if (days > 0)
            {
                code.RewardDaysEarned += days;
                await GiveAsync(inviter, days, now, ct);
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task GiveAsync(Guid userId, int days, DateTimeOffset now, CancellationToken ct)
    {
        var grant = await db.Grants.SingleOrDefaultAsync(g => g.UserId == userId, ct);
        if (grant is null) db.Grants.Add(new Grant { UserId = userId, PlanCode = "premium", EndsAt = ReferralRules.Extend(null, now, days) });
        else grant.EndsAt = ReferralRules.Extend(grant.EndsAt, now, days);
    }

    public async Task EraseUserAsync(Guid userId, CancellationToken ct)
    {
        await db.Grants.Where(g => g.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Redemptions.Where(r => r.RedeemerId == userId).ExecuteDeleteAsync(ct);
        await db.Redemptions.Where(r => r.CodeUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(r => r.CodeUserId, (Guid?)null), ct);
        await db.Codes.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
