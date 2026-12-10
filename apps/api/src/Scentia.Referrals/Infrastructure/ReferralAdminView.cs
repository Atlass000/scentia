using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Referrals.Infrastructure;

public sealed class ReferralAdminView(ReferralsDb db, TimeProvider clock) : IReferralAdmin, IModuleHealth
{
    public async Task<UserReferralSummary> GetUserAsync(Guid userId, CancellationToken ct)
    {
        var code = await db.Codes.AsNoTracking().SingleOrDefaultAsync(c => c.UserId == userId, ct);
        var redemption = await db.Redemptions.AsNoTracking().SingleOrDefaultAsync(r => r.RedeemerId == userId, ct);
        var grant = await db.Grants.AsNoTracking().SingleOrDefaultAsync(g => g.UserId == userId, ct);
        var now = clock.GetUtcNow();
        return new UserReferralSummary(redemption is not null, redemption is { RewardedAt: null }, code?.Uses ?? 0, code?.RewardDaysEarned ?? 0, grant is { } g && g.EndsAt > now ? g.EndsAt : null);
    }

    public async Task<int> CountRunningGrantsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db.Grants.CountAsync(g => g.EndsAt > now, ct);
    }

    public async Task<ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("referrals", db, ct);
}
