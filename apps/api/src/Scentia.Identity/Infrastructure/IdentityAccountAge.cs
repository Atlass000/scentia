using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Identity.Infrastructure;

public sealed class IdentityAccountAge(IdentityDb db) : IAccountAge
{
    public async Task<DateTimeOffset?> GetCreatedAtAsync(Guid userId, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (DateTimeOffset?)u.CreatedAt).FirstOrDefaultAsync(ct);
}
