using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Identity.Infrastructure;

public sealed class IdentityAccountAge(IdentityDb db) : IAccountAge
{
    public async Task<DateTimeOffset?> GetCreatedAtAsync(Guid userId, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (DateTimeOffset?)u.CreatedAt).FirstOrDefaultAsync(ct);
}

public sealed class IdentityAccountAges(IdentityDb db) : IAccountAges
{
    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> GetCreatedAtAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DateTimeOffset>();
        // Accounts an admin locked (a lock of more than a day; short sign-in lockouts do not count) are left out, so their ratings weigh 0.
        var lockedAfter = DateTimeOffset.UtcNow.AddDays(1);
        foreach (var chunk in userIds.Chunk(1000))
        {
            var rows = await db.Users.AsNoTracking().Where(u => chunk.Contains(u.Id) && !(u.LockoutEnd != null && u.LockoutEnd > lockedAfter)).Select(u => new { u.Id, u.CreatedAt }).ToListAsync(ct);
            foreach (var row in rows)
            {
                result[row.Id] = row.CreatedAt;
            }
        }

        return result;
    }
}
