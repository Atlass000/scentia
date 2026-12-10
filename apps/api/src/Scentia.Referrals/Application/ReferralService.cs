using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Scentia.Contracts;
using Scentia.Referrals.Domain;

namespace Scentia.Referrals.Application;

public sealed record ReferralView(
    string Code, int Uses, int MaxUses, int RewardDays, int EarnedDays, int InviterCapDays,
    bool Redeemed, bool RewardPending, bool CanRedeem, DateTimeOffset? GrantEndsAt);

public sealed record RedeemResponse(bool Ok, RedeemRejection? Reason);

public sealed class ReferralService(IReferralStore store, IAccountAge ages, IOptions<ReferralOptions> options, TimeProvider clock)
{
    public async Task<ReferralView> GetAsync(Guid userId, CancellationToken ct)
    {
        var o = options.Value;
        var now = clock.GetUtcNow();
        var code = await store.GetOrCreateCodeAsync(userId, NewCode, now, ct);
        var redemption = await store.GetRedemptionAsync(userId, ct);
        var grant = await store.GetGrantAsync(userId, ct);
        var created = await ages.GetCreatedAtAsync(userId, ct);
        var canRedeem = redemption is null && created is { } c && now - c <= TimeSpan.FromDays(o.WindowDays);
        return new ReferralView(
            code.Code, code.Uses, o.MaxUses, o.RewardDays, code.RewardDaysEarned, o.InviterCapDays,
            redemption is not null, redemption is { RewardedAt: null }, canRedeem,
            grant is { } g && g.EndsAt > now ? g.EndsAt : null);
    }

    public async Task<RedeemResponse> RedeemAsync(Guid userId, string? raw, CancellationToken ct)
    {
        // A malformed code and an unknown code look the same to the caller.
        if (ReferralRules.Normalize(raw) is not { } code) return new RedeemResponse(false, RedeemRejection.NotFound);
        var result = await store.RedeemAsync(userId, code, await ages.GetCreatedAtAsync(userId, ct), options.Value, clock.GetUtcNow(), ct);
        return new RedeemResponse(result.Outcome == RedeemOutcome.Redeemed, result.Reason);
    }

    private static string NewCode() =>
        string.Create(ReferralRules.CodeLength, 0, static (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = ReferralRules.Alphabet[RandomNumberGenerator.GetInt32(ReferralRules.Alphabet.Length)];
        });
}

/// <summary>Referrals' answer to "does this user have a granted plan right now".</summary>
public sealed class GrantSource(IReferralStore store, TimeProvider clock) : IPlanGrantSource
{
    public async Task<string?> GetGrantedPlanAsync(Guid userId, CancellationToken ct) =>
        await store.GetGrantAsync(userId, ct) is { } g && g.EndsAt > clock.GetUtcNow() ? g.PlanCode : null;
}

/// <summary>After the new user's first search, a pending redemption pays out.</summary>
public sealed class RewardListener(IReferralStore store, IOptions<ReferralOptions> options, TimeProvider clock) : ISearchCompletedListener
{
    public async Task OnSearchCompletedAsync(Guid userId, CancellationToken ct) =>
        await store.PayOutAsync(userId, options.Value, clock.GetUtcNow(), ct);
}

public sealed class ReferralUserData(IReferralStore store) : IUserDataExporter, IUserDataEraser
{
    public string Name => "referrals";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct)
    {
        var code = await store.GetCodeAsync(userId, ct);
        var redemption = await store.GetRedemptionAsync(userId, ct);
        var grant = await store.GetGrantAsync(userId, ct);
        return new
        {
            code = code is null ? null : new { code.Code, code.Uses, code.RewardDaysEarned },
            redeemedFriendsCodeAt = redemption?.RedeemedAt,
            rewardPaidAt = redemption?.RewardedAt,
            grant = grant is null ? null : new { grant.PlanCode, grant.EndsAt },
        };
    }

    public Task EraseAsync(Guid userId, CancellationToken ct) => store.EraseUserAsync(userId, ct);
}
