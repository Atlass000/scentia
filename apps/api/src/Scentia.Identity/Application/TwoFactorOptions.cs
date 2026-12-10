namespace Scentia.Identity.Application;

/// <summary>Settings under <c>Security:TwoFactor</c>. Two-step sign-in is required for everyone unless a test host turns it off.</summary>
public sealed class TwoFactorOptions
{
    public bool Required { get; set; } = true;

    public string Issuer { get; set; } = "Scentia";
}

/// <summary>Stores recovery code hashes. Implemented by the Identity infrastructure.</summary>
public interface IRecoveryCodeStore
{
    Task ReplaceAsync(Guid userId, IReadOnlyList<string> hashes, CancellationToken ct);

    /// <summary>Marks the code used and returns true only if it existed and was unused (atomic, so it works once).</summary>
    Task<bool> TryRedeemAsync(Guid userId, string hash, CancellationToken ct);

    Task<int> CountUnusedAsync(Guid userId, CancellationToken ct);
}
