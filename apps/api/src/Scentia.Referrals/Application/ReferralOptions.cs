namespace Scentia.Referrals.Application;

public sealed class ReferralOptions
{
    public int RewardDays { get; set; } = 30;
    public int MaxUses { get; set; } = 50;
    public int WindowDays { get; set; } = 7;

    /// <summary>The most reward days one person can earn as inviter in total.</summary>
    public int InviterCapDays { get; set; } = 360;
}
