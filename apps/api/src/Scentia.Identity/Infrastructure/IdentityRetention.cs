using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Identity.Infrastructure;

/// <summary>Identity's scheduled cleanup (docs/DATA_PRIVACY.md): audit events lose IP and browser after 12 months and are deleted after 24.</summary>
public sealed class IdentityRetention(IdentityDb db) : IRetentionTask
{
    public const int ClientDataMonths = 12;
    public const int EventMonths = 24;

    public string Name => "identity";

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var erased = await db.AuditEvents
            .Where(e => e.At < now.AddMonths(-ClientDataMonths) && (e.IpAddress != null || e.UserAgent != null))
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IpAddress, (string?)null).SetProperty(e => e.UserAgent, (string?)null), cancellationToken);
        var deleted = await db.AuditEvents.Where(e => e.At < now.AddMonths(-EventMonths)).ExecuteDeleteAsync(cancellationToken);
        return erased + deleted;
    }
}
