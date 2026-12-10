using Microsoft.EntityFrameworkCore;
using Scentia.Identity.Application;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Infrastructure;

public sealed class EfAuditLog(IdentityDb db, TimeProvider clock) : IAuditLog
{
    private const int MaxUserAgent = 256;

    public async Task WriteAsync(string type, Guid? userId, ClientInfo client, string? detail, CancellationToken cancellationToken)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            Id = Guid.NewGuid(),
            At = clock.GetUtcNow(),
            Type = type,
            UserId = userId,
            IpAddress = client.IpAddress,
            UserAgent = client.UserAgent is { Length: > MaxUserAgent } ua ? ua[..MaxUserAgent] : client.UserAgent,
            Detail = detail,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ForgetClientDataAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.AuditEvents
            .Where(e => e.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.IpAddress, (string?)null).SetProperty(e => e.UserAgent, (string?)null), cancellationToken);
}
