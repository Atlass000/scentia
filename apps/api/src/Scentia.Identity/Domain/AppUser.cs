using Microsoft.AspNetCore.Identity;

namespace Scentia.Identity.Domain;

/// <summary>
/// A registered user. Identity is a generic subdomain, so the entity builds on ASP.NET Core Identity
/// instead of reinventing credentials, lockout and token handling (see ADR-020).
/// </summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
