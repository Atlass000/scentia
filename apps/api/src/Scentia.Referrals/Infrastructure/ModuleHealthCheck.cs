using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;

namespace Scentia.Referrals.Infrastructure;

internal static class ModuleHealthCheck
{
    /// <summary>Can the module reach its database, and how many migrations are still waiting? Never throws.</summary>
    public static async Task<ModuleHealth> RunAsync(string module, DbContext db, CancellationToken ct)
    {
        try
        {
            if (!await db.Database.CanConnectAsync(ct)) return new ModuleHealth(module, false, 0);
            return new ModuleHealth(module, true, (await db.Database.GetPendingMigrationsAsync(ct)).Count());
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new ModuleHealth(module, false, 0);
        }
    }
}
