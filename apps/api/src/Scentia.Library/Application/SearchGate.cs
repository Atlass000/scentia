using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scentia.Contracts;
using Scentia.Library.Domain;

namespace Scentia.Library.Application;

/// <summary>Plan limits and history around every search (PRD F-06, F-07).</summary>
public sealed class SearchGate(
    ILibraryStore store, IUserPlan plans, IOptions<LibraryOptions> options, TimeProvider clock,
    IEnumerable<ISearchCompletedListener> listeners, Microsoft.Extensions.Logging.ILogger<SearchGate> log,
    IVisitorAllowanceToken visitorTokens) : ISearchGate
{
    public async Task<SearchAdmission> AdmitAsync(Guid? userId, string? clientAddress, string? visitorToken, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var tomorrow = new DateTimeOffset(today.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var nextMonth = new DateTimeOffset(new DateOnly(today.Year, today.Month, 1).AddMonths(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        if (userId is { } id)
        {
            var plan = await plans.GetAsync(id, ct);
            var r = await store.TryConsumeAsync(id, today, plan.DailySearches, plan.MonthlySearches, ct);
            if (!r.Allowed)
            {
                var resets = r.DenyReason == "monthly" ? nextMonth : tomorrow;
                return new SearchAdmission(false, r.DenyReason, resets, 0, 0, false, id, null, today);
            }

            return new SearchAdmission(true, null, null, Remaining(plan.DailySearches, r.UsedToday), Remaining(plan.MonthlySearches, r.UsedThisMonth), false, id, null, today);
        }

        // Visitors without an account, layer 1: a monthly allowance per browser, kept in a protected cookie (no server data).
        // A missing, tampered or previous-month cookie counts as nothing used. Checked first: costs no database call.
        var o = options.Value;
        var month = today.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var saved = visitorTokens.Read(visitorToken);
        var usedThisMonth = saved is not null && saved.Month == month ? Math.Max(0, saved.Used) : 0;
        if (usedThisMonth >= o.AnonymousMonthlySearches)
        {
            return new SearchAdmission(false, "visitor_monthly", nextMonth, 0, 0, true, null, null, today);
        }

        // Layer 2: a daily backstop per pseudonymous key (hash of day and address), kept two days only.
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{today:O}|{clientAddress ?? "unknown"}")));
        var anon = await store.TryConsumeAnonymousAsync(key, today, o.AnonymousDailySearches, ct);
        if (!anon.Allowed)
        {
            return new SearchAdmission(false, "daily", tomorrow, 0, Remaining(o.AnonymousMonthlySearches, usedThisMonth), true, null, key, today);
        }

        var used = usedThisMonth + 1;
        var leftThisMonth = Remaining(o.AnonymousMonthlySearches, used);
        return new SearchAdmission(
            true, null, null, Math.Min(Remaining(o.AnonymousDailySearches, anon.UsedToday), leftThisMonth), leftThisMonth,
            true, null, key, today, visitorTokens.Write(new VisitorAllowance(month, used)), nextMonth);
    }

    private static int Remaining(int limit, int used) => limit == int.MaxValue ? int.MaxValue : Math.Max(0, limit - used);

    public async Task CompleteAsync(SearchAdmission admission, IReadOnlyList<string> noteIds, string preference, IReadOnlyList<string> resultIds, CancellationToken ct)
    {
        if (admission.UserId is not { } userId) return;
        var o = options.Value;
        var now = clock.GetUtcNow();
        await store.AddHistoryAsync(
            new SearchHistoryEntry
            {
                Id = Guid.NewGuid(), UserId = userId, NoteIds = noteIds.ToList(), Preference = preference,
                ResultIds = resultIds.Take(10).ToList(), CreatedAt = now,
            },
            o.HistoryKeep, now.AddMonths(-o.HistoryMonths), ct);

        foreach (var listener in listeners)
        {
            try
            {
                await listener.OnSearchCompletedAsync(userId, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "A search listener failed; the search itself is unaffected.");
            }
        }
    }

    public async Task RefundAsync(SearchAdmission admission, CancellationToken ct)
    {
        if (!admission.Allowed) return;
        if (admission.UserId is { } id) await store.RefundAsync(id, admission.Day, ct);
        else if (admission.AnonymousKey is { } key) await store.RefundAnonymousAsync(key, admission.Day, ct);
    }
}

/// <summary>Free limits unless a paid plan (Billing, through <see cref="IPaidPlanSource"/>) says otherwise.</summary>
public sealed class UserPlanProvider(IOptions<LibraryOptions> options, IEnumerable<IPaidPlanSource> paid) : IUserPlan
{
    public async Task<PlanLimits> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        foreach (var source in paid)
        {
            if (await source.GetAsync(userId, cancellationToken) is { } plan) return plan;
        }

        var o = options.Value;
        return new PlanLimits("free", o.FreeDailySearches, o.FreeMonthlySearches, o.FreeFavorites);
    }
}
