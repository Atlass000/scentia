namespace Scentia.Identity.Application;

/// <summary>Decides whether a sign-up comes from a person (bot protection, see the human-check design).</summary>
public interface IHumanCheck
{
    /// <summary>True only when the provider confirmed the token. A missing token, a failed check or an outage is false.</summary>
    Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken);
}

/// <summary>Used when the check is switched off (tests, local work). Refused in Production by the start-up check.</summary>
public sealed class NoHumanCheck : IHumanCheck
{
    public Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken) => Task.FromResult(true);
}
