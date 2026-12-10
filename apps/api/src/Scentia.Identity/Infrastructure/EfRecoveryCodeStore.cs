using Microsoft.EntityFrameworkCore;
using Scentia.Identity.Application;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Infrastructure;

public sealed class EfRecoveryCodeStore(IdentityDb db) : IRecoveryCodeStore
{
    public async Task ReplaceAsync(Guid userId, IReadOnlyList<string> hashes, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.RecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        db.RecoveryCodes.AddRange(hashes.Select(h => new RecoveryCode { Id = Guid.NewGuid(), UserId = userId, CodeHash = h }));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<bool> TryRedeemAsync(Guid userId, string hash, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var changed = await db.RecoveryCodes
            .Where(c => c.UserId == userId && c.CodeHash == hash && c.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, now), ct);
        return changed == 1;
    }

    public Task<int> CountUnusedAsync(Guid userId, CancellationToken ct) =>
        db.RecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAt == null, ct);
}
