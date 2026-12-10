namespace Scentia.Referrals.Domain;

public sealed class ReferralCode
{
    public Guid UserId { get; set; }
    public string Code { get; set; } = string.Empty;

    /// <summary>Redemptions so far (pending or paid out). Never goes down, even when an account is deleted.</summary>
    public int Uses { get; set; }

    public int RewardDaysEarned { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Redemption
{
    public Guid RedeemerId { get; set; }

    /// <summary>The inviter; set to null when the inviter deletes their account.</summary>
    public Guid? CodeUserId { get; set; }

    public DateTimeOffset RedeemedAt { get; set; }

    /// <summary>Null while the reward waits for the redeemer's first search.</summary>
    public DateTimeOffset? RewardedAt { get; set; }
}

/// <summary>Premium given as a reward, until <see cref="EndsAt"/>.</summary>
public sealed class Grant
{
    public Guid UserId { get; set; }
    public string PlanCode { get; set; } = "premium";
    public DateTimeOffset EndsAt { get; set; }
}

public enum RedeemRejection { NotFound, OwnCode, AlreadyRedeemed, AccountTooOld, Exhausted }

public static class ReferralRules
{
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int CodeLength = 8;

    /// <summary>Upper-cases and removes spaces and dashes; null when the result cannot be a code.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 32) return null;
        var code = new string(raw.Where(c => c is not (' ' or '-' or '\t')).Select(char.ToUpperInvariant).ToArray());
        return code.Length == CodeLength && code.All(c => Alphabet.Contains(c)) ? code : null;
    }

    public static RedeemRejection? Check(Guid redeemer, DateTimeOffset? redeemerCreatedAt, bool alreadyRedeemed, ReferralCode? code, int maxUses, int windowDays, DateTimeOffset now)
    {
        if (code is null) return RedeemRejection.NotFound;
        if (code.UserId == redeemer) return RedeemRejection.OwnCode;
        if (alreadyRedeemed) return RedeemRejection.AlreadyRedeemed;
        if (redeemerCreatedAt is not { } created || now - created > TimeSpan.FromDays(windowDays)) return RedeemRejection.AccountTooOld;
        if (code.Uses >= maxUses) return RedeemRejection.Exhausted;
        return null;
    }

    /// <summary>New end of a grant: <paramref name="days"/> added to whichever is later, now or the current end.</summary>
    public static DateTimeOffset Extend(DateTimeOffset? currentEnd, DateTimeOffset now, int days) =>
        (currentEnd is { } end && end > now ? end : now).AddDays(days);

    /// <summary>Days an inviter still earns for one more friend, given what was earned and the cap.</summary>
    public static int InviterDays(int earned, int rewardDays, int cap) => Math.Max(0, Math.Min(rewardDays, cap - earned));
}
