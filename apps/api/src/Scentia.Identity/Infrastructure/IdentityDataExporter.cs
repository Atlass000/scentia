using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Identity.Infrastructure;

/// <summary>The account itself: profile and the security events recorded about it.</summary>
public sealed class IdentityDataExporter(IdentityDb db) : IUserDataExporter
{
    public string Name => "account";

    public async Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.Email, u.DisplayName, u.CreatedAt, u.EmailConfirmed, u.DateOfBirth, u.AgeConfirmedAt, u.TermsAcceptedAt, u.TermsVersion, u.MarketingConsentAt, u.TwoFactorEnabled })
            .FirstOrDefaultAsync(cancellationToken);
        var events = await db.AuditEvents.AsNoTracking().Where(e => e.UserId == userId).OrderBy(e => e.At)
            .Select(e => new { e.At, e.Type, e.IpAddress, e.UserAgent })
            .Take(1000)
            .ToListAsync(cancellationToken);
        return new { profile = user, securityEvents = events };
    }
}
