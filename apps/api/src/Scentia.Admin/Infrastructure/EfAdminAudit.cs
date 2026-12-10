using Microsoft.EntityFrameworkCore;
using Scentia.Admin.Application;
using Scentia.Admin.Domain;
using Scentia.Contracts;

namespace Scentia.Admin.Infrastructure;

public sealed class EfAdminAudit(AdminDb db) : IAdminAudit
{
    public async Task WriteAsync(AdminAction action, CancellationToken ct)
    {
        db.Actions.Add(action);
        await db.SaveChangesAsync(ct);
    }

    public async Task<PageOf<AdminAction>> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, 25);
        var total = await db.Actions.CountAsync(ct);
        var items = await db.Actions.AsNoTracking().OrderByDescending(a => a.At).ThenBy(a => a.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PageOf<AdminAction>(items, page, pageSize, total);
    }
}
