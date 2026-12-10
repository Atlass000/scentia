using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Scentia.Contracts;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Infrastructure;

/// <summary>Identity's side of the admin area. Never exposes password hashes, tokens or IP addresses.</summary>
public sealed class IdentityUserAdmin(IdentityDb db, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, SignInManager<AppUser> signIn, TimeProvider clock,
    Scentia.Identity.Application.IRecoveryCodeStore recoveryCodes, Scentia.Identity.Application.IMailSender mail) : IUserAdmin, IModuleHealth
{
    public const string AdminRole = "Admin";
    public const int MaxPageSize = 25;

    public async Task<PageOf<AdminUserRow>> SearchAsync(string? query, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var q = db.Users.AsNoTracking().AsQueryable();
        var text = query?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            text = text[..Math.Min(text.Length, 100)];
            if (Guid.TryParse(text, out var id)) q = q.Where(u => u.Id == id);
            else
            {
                var normalized = text.ToUpperInvariant();
                q = q.Where(u => u.NormalizedEmail!.StartsWith(normalized));
            }
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(u => u.NormalizedEmail).ThenBy(u => u.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var adminIds = await AdminIdsAsync(rows.Select(r => r.Id).ToList(), ct);
        return new PageOf<AdminUserRow>(rows.Select(u => Row(u, adminIds.Contains(u.Id))).ToList(), page, pageSize, total);
    }

    private AdminUserRow Row(AppUser u, bool isAdmin) => new(
        u.Id, u.Email ?? string.Empty, u.DisplayName, u.EmailConfirmed, u.LockoutEnd is { } end && end > clock.GetUtcNow(), isAdmin, u.CreatedAt);

    private async Task<HashSet<Guid>> AdminIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        (await (from ur in db.UserRoles
                join r in db.Roles on ur.RoleId equals r.Id
                where r.Name == AdminRole && userIds.Contains(ur.UserId)
                select ur.UserId).ToListAsync(ct)).ToHashSet();

    public async Task<AdminUserRow?> GetAsync(Guid id, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return u is null ? null : Row(u, (await AdminIdsAsync([id], ct)).Contains(id));
    }

    // Read from the database on every call, so taking the role away works at once and not when the cookie expires.
    public async Task<bool> IsAdminAsync(Guid userId, CancellationToken ct) => (await AdminIdsAsync([userId], ct)).Contains(userId);

    public async Task<bool> VerifyPasswordAsync(Guid userId, string? password, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(password) || password.Length > 256) return false;
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return false;
        // Wrong passwords count towards the normal lockout, so this cannot be used to guess the password.
        return (await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)).Succeeded;
    }

    public async Task<bool> LockAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return false;
        await users.SetLockoutEnabledAsync(user, true);
        await users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        await users.UpdateSecurityStampAsync(user);
        return true;
    }

    public async Task<bool> UnlockAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return false;
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return true;
    }

    public async Task<bool> ResetTwoFactorAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return false;
        user.TotpSecret = null;
        user.TotpLastStep = 0;
        user.TwoFactorEnabled = false;
        await users.UpdateAsync(user);
        await recoveryCodes.ReplaceAsync(user.Id, [], ct);
        await users.UpdateSecurityStampAsync(user);
        try
        {
            await mail.SendAsync(new Scentia.Identity.Application.MailContent(user.Email!, "Two-step sign-in was reset on your Scentia account",
                "Scentia support reset the two-step sign-in of your account at your request. You will set it up again the next time you sign in. If you did not ask for this, change your password now and contact us."), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The reset stands even if the notice cannot be sent.
        }

        return true;
    }

    public async Task<bool> SignOutEverywhereAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return false;
        await users.UpdateSecurityStampAsync(user);
        return true;
    }

    public async Task<(int Granted, int Revoked)> ApplyAdminListAsync(IReadOnlyCollection<string> emails, CancellationToken ct)
    {
        if (!await roles.RoleExistsAsync(AdminRole)) await roles.CreateAsync(new IdentityRole<Guid>(AdminRole) { Id = Guid.NewGuid() });
        var wanted = emails.Select(e => e.Trim().ToUpperInvariant()).Where(e => e.Length > 0).ToHashSet();
        var granted = 0;
        var revoked = 0;

        foreach (var member in await users.GetUsersInRoleAsync(AdminRole))
        {
            if (member.NormalizedEmail is { } e && wanted.Contains(e) && member.EmailConfirmed) continue;
            await users.RemoveFromRoleAsync(member, AdminRole);
            revoked++;
        }

        foreach (var normalized in wanted)
        {
            var user = await users.FindByEmailAsync(normalized);
            if (user is null || !user.EmailConfirmed || await users.IsInRoleAsync(user, AdminRole)) continue;
            await users.AddToRoleAsync(user, AdminRole);
            granted++;
        }

        return (granted, revoked);
    }

    public async Task<ModuleHealth> CheckAsync(CancellationToken ct) => await ModuleHealthCheck.RunAsync("identity", db, ct);

    public async Task<UserStats> GetStatsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return new UserStats(
            await db.Users.CountAsync(ct),
            await db.Users.CountAsync(u => u.EmailConfirmed, ct),
            await db.Users.CountAsync(u => u.LockoutEnd > now, ct));
    }
}
