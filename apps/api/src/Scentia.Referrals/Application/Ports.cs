using Scentia.Referrals.Domain;

namespace Scentia.Referrals.Application;

public enum RedeemOutcome { Redeemed, Rejected }

public sealed record RedeemResult(RedeemOutcome Outcome, RedeemRejection? Reason);

public interface IReferralStore
{
    /// <summary>The user's code, created with <paramref name="newCode"/> on first use.</summary>
    Task<ReferralCode> GetOrCreateCodeAsync(Guid userId, Func<string> newCode, DateTimeOffset now, CancellationToken ct);

    Task<ReferralCode?> GetCodeAsync(Guid userId, CancellationToken ct);

    Task<Redemption?> GetRedemptionAsync(Guid redeemerId, CancellationToken ct);

    Task<Grant?> GetGrantAsync(Guid userId, CancellationToken ct);

    /// <summary>Checks the rules and records a pending redemption in one transaction (locked per code).</summary>
    Task<RedeemResult> RedeemAsync(Guid redeemerId, string code, DateTimeOffset? redeemerCreatedAt, ReferralOptions options, DateTimeOffset now, CancellationToken ct);

    /// <summary>Pays out a pending redemption (both sides) once; true when something was paid.</summary>
    Task<bool> PayOutAsync(Guid redeemerId, ReferralOptions options, DateTimeOffset now, CancellationToken ct);

    Task EraseUserAsync(Guid userId, CancellationToken ct);
}
