using Microsoft.EntityFrameworkCore;
using Scentia.Billing.Domain;
using Scentia.Contracts;

namespace Scentia.Billing.Infrastructure;

/// <summary>Billing's side of the admin area: counts and one user's plan. Shows no Stripe ids.</summary>
public sealed class BillingAdminView(BillingDb db, TimeProvider clock) : IBillingAdmin, IModuleHealth
{
    public async Task<IReadOnlyList<PlanCount>> CountSubscriptionsAsync(CancellationToken ct) =>
        (await db.Subscriptions.AsNoTracking().GroupBy(s => new { s.PlanCode, s.Status }).Select(g => new { g.Key.PlanCode, g.Key.Status, Count = g.Count() }).ToListAsync(ct))
        .OrderBy(x => x.PlanCode).ThenBy(x => x.Status).Select(x => new PlanCount(x.PlanCode, x.Status, x.Count)).ToList();

    public async Task<UserPlanSummary> GetUserPlanAsync(Guid userId, CancellationToken ct)
    {
        var s = await db.Subscriptions.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct);
        var plan = PlanRules.PaidPlan(s, clock.GetUtcNow());
        return new UserPlanSummary(plan ?? "free", s?.Status ?? "none", s?.CurrentPeriodEnd);
    }

    public async Task<ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("billing", db, ct);
}
