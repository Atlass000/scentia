using System.Reflection;
using System.Text.Json;
using Scentia.Admin.Domain;
using Scentia.Contracts;

namespace Scentia.Admin.Application;

public interface IAdminAudit
{
    Task WriteAsync(AdminAction action, CancellationToken ct);

    Task<PageOf<AdminAction>> ListAsync(int page, int pageSize, CancellationToken ct);
}

public sealed record Dashboard(
    UserStats Users, CatalogStats Fragrances, IReadOnlyList<PlanCount> Subscriptions, int RunningInviteGrants,
    IReadOnlyList<ModuleHealth> Health, bool Healthy, string Version, DateTimeOffset ServerTime);

public sealed record AdminUserDetail(AdminUserRow User, UserPlanSummary Plan, UserReferralSummary Referral);

public enum GuardResult { Ok, NotFound, WrongPassword, Protected }

public sealed record AdminActionRow(Guid Id, DateTimeOffset At, Guid AdminId, string Action, string TargetType, string TargetId, string? Detail);

/// <summary>Everything an admin can do, in one place, so every change is checked and written to the audit trail the same way.</summary>
public sealed class AdminService(
    ICatalogAdmin catalog, ICatalogQuality quality, ICatalogReview review, IUserAdmin users, IBillingAdmin billing, IReferralAdmin referrals,
    ICommunityModeration community, ISellerAdmin sellers, ICatalogStaging staging, IInvitationAdmin invitations, IEnumerable<IModuleHealth> health, IAdminAudit audit, TimeProvider clock)
{
    public async Task<Dashboard> GetDashboardAsync(CancellationToken ct)
    {
        var modules = new List<ModuleHealth>();
        foreach (var h in health) modules.Add(await h.CheckAsync(ct));
        var ok = modules.All(m => m.DatabaseReachable && m.PendingMigrations == 0);
        return new Dashboard(
            await users.GetStatsAsync(ct), await catalog.GetStatsAsync(ct), await billing.CountSubscriptionsAsync(ct),
            await referrals.CountRunningGrantsAsync(ct), modules.OrderBy(m => m.Module).ToList(), ok,
            typeof(AdminService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "unknown",
            clock.GetUtcNow());
    }

    public Task<PageOf<AdminFragranceRow>> SearchFragrancesAsync(string? query, string? status, int page, CancellationToken ct) =>
        catalog.SearchAsync(query, status, page, 25, ct);

    public Task<AdminFragranceDetail?> GetFragranceAsync(string id, CancellationToken ct) => catalog.GetAsync(id, ct);

    public async Task<bool> SetFragranceHiddenAsync(Guid adminId, string id, bool hidden, CancellationToken ct)
    {
        if (!await catalog.SetHiddenAsync(id, hidden, ct)) return false;
        await Record(adminId, hidden ? AdminActions.CatalogHide : AdminActions.CatalogUnhide, "fragrance", id, null, ct);
        return true;
    }

    public async Task<EditResult> EditFragranceAsync(Guid adminId, string id, FragranceEdit edit, CancellationToken ct)
    {
        var result = await catalog.UpdateAsync(id, edit, ct);
        if (result.Ok && result.Changes.Count > 0)
        {
            await Record(adminId, AdminActions.CatalogEdit, "fragrance", id, JsonSerializer.Serialize(result.Changes), ct);
        }

        return result;
    }

    public async Task<V2MigrationResult> MigrateCatalogToV2Async(Guid adminId, CancellationToken ct)
    {
        var result = await quality.MigrateToV2Async(ct);
        await Record(adminId, AdminActions.CatalogMigrateV2, "catalog", "v2", JsonSerializer.Serialize(result), ct);
        return result;
    }

    public Task<IReadOnlyList<SellerRow>> ListSellersAsync(CancellationToken ct) => sellers.ListSellersAsync(ct);

    public async Task<SellerResult> CreateSellerAsync(Guid adminId, SellerInput input, CancellationToken ct)
    {
        var result = await sellers.CreateSellerAsync(input, ct);
        if (result.Ok) await Record(adminId, AdminActions.SellerCreate, "seller", result.Id!, JsonSerializer.Serialize(new { input.Name, input.SiteUrl }), ct);
        return result;
    }

    /// <summary>Pausing hides a shop's prices from every page, so it needs the admin's password again.</summary>
    public async Task<GuardResult> SetSellerStatusAsync(Guid adminId, string id, string status, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return GuardResult.WrongPassword;
        if (!await sellers.SetSellerStatusAsync(id, status, ct)) return GuardResult.NotFound;
        await Record(adminId, AdminActions.SellerStatus, "seller", id, JsonSerializer.Serialize(new { status }), ct);
        return GuardResult.Ok;
    }

    public Task<IReadOnlyList<InvitationRow>> ListInvitationsAsync(CancellationToken ct) => invitations.ListAsync(ct);

    /// <summary>The codes are shown once, in this answer; only their hashes are stored. The audit trail keeps the count, not the codes.</summary>
    public async Task<InvitationBatch> CreateInvitationsAsync(Guid adminId, int count, int days, string? note, CancellationToken ct)
    {
        var batch = await invitations.CreateAsync(count, days, note, ct);
        await Record(adminId, AdminActions.InvitationsCreate, "invitation", "batch", JsonSerializer.Serialize(new { count = batch.Codes.Count, days }), ct);
        return batch;
    }

    public Task<StagingPage> ListStagingAsync(string? status, int page, CancellationToken ct) => staging.ListAsync(status, page, 25, ct);

    /// <summary>Publishing a record from an open source changes what the public sees, so approving needs the admin's password again.</summary>
    public async Task<(GuardResult Guard, StagingDecision Decision)> ApproveStagingAsync(Guid adminId, Guid id, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, new StagingDecision(StagingOutcome.Ok, null));
        var decision = await staging.ApproveAsync(id, adminId, ct);
        if (decision.Outcome == StagingOutcome.Ok) await Record(adminId, AdminActions.StagingApprove, "staging", id.ToString(), JsonSerializer.Serialize(new { fragranceId = decision.FragranceId }), ct);
        return (GuardResult.Ok, decision);
    }

    /// <summary>
    /// Brings a CSV file into the intake queue. Needs the admin's password again. The audit trail keeps the label and the counts, never the file or the password.
    /// <paramref name="permissionConfirmed"/>: the admin states the sender gave written permission for rows marked <c>permission</c>.
    /// </summary>
    public async Task<(GuardResult Guard, CsvImportResult Result)> ImportStagingAsync(Guid adminId, string? label, string? csv, bool permissionConfirmed, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, new CsvImportResult(false, null, 0, 0, 0, 0, 0, []));
        var result = await staging.ImportCsvAsync(label ?? "", csv ?? "", permissionConfirmed, ct);
        if (result.Accepted)
            await Record(adminId, AdminActions.StagingImport, "staging", "csv:" + label, JsonSerializer.Serialize(new { label, permissionConfirmed, result.Rows, result.Added, result.Duplicates, result.Blocked, result.Invalid }), ct);
        return (GuardResult.Ok, result);
    }

    public async Task<(GuardResult Guard, StagingDecision Decision)> RejectStagingAsync(Guid adminId, Guid id, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, new StagingDecision(StagingOutcome.Ok, null));
        var decision = await staging.RejectAsync(id, adminId, ct);
        if (decision.Outcome == StagingOutcome.Ok) await Record(adminId, AdminActions.StagingReject, "staging", id.ToString(), null, ct);
        return (GuardResult.Ok, decision);
    }

    public Task<IReadOnlyList<FeedRow2>> ListFeedsAsync(CancellationToken ct) => sellers.ListFeedsAsync(ct);

    /// <summary>Starting to read a shop's feed is an outbound change, so it needs the admin's password again.</summary>
    public async Task<(GuardResult Guard, SellerResult Result)> SaveFeedAsync(Guid adminId, string sellerId, string? url, bool enabled, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, new SellerResult(null, []));
        var result = await sellers.SaveFeedAsync(sellerId, url, enabled, ct);
        if (result.Ok) await Record(adminId, AdminActions.FeedSave, "seller", sellerId, JsonSerializer.Serialize(new { url, enabled }), ct);
        return (GuardResult.Ok, result);
    }

    public Task<IReadOnlyList<MatchRow>> ListMatchesAsync(string? status, string? sellerId, CancellationToken ct) => sellers.ListMatchesAsync(status, sellerId, ct);

    public Task<IReadOnlyList<FeedMatchRule>> ListFeedMatchesAsync(CancellationToken ct) => sellers.ListFeedMatchesAsync(ct);

    public Task<IReadOnlyList<AdminPricePoint>> ListPricePointsAsync(string fragranceId, CancellationToken ct) => sellers.ListPricePointsAsync(fragranceId, ct);

    /// <summary>Linking a shop row to a variant changes what the public sees, so every decision here needs the admin's password again.</summary>
    public async Task<(GuardResult Guard, MatchOutcome Outcome)> ConfirmMatchAsync(Guid adminId, Guid id, string? variantId, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, MatchOutcome.Ok);
        var outcome = await sellers.ConfirmMatchAsync(id, variantId, adminId, ct);
        if (outcome == MatchOutcome.Ok) await Record(adminId, AdminActions.MatchConfirm, "match", id.ToString(), JsonSerializer.Serialize(new { variantId }), ct);
        return (GuardResult.Ok, outcome);
    }

    public async Task<(GuardResult Guard, MatchOutcome Outcome)> RejectMatchAsync(Guid adminId, Guid id, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, MatchOutcome.Ok);
        var outcome = await sellers.RejectMatchAsync(id, adminId, ct);
        if (outcome == MatchOutcome.Ok) await Record(adminId, AdminActions.MatchReject, "match", id.ToString(), null, ct);
        return (GuardResult.Ok, outcome);
    }

    public async Task<(GuardResult Guard, MatchOutcome Outcome)> ReopenMatchAsync(Guid adminId, Guid id, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, MatchOutcome.Ok);
        var outcome = await sellers.ReopenMatchAsync(id, ct);
        if (outcome == MatchOutcome.Ok) await Record(adminId, AdminActions.MatchReopen, "match", id.ToString(), null, ct);
        return (GuardResult.Ok, outcome);
    }

    public async Task<GuardResult> RevokeFeedMatchAsync(Guid adminId, Guid id, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return GuardResult.WrongPassword;
        if (!await sellers.RevokeFeedMatchAsync(id, ct)) return GuardResult.NotFound;
        await Record(adminId, AdminActions.MatchRevoke, "feed_match", id.ToString(), null, ct);
        return GuardResult.Ok;
    }

    public async Task<(GuardResult Guard, MatchOutcome Outcome)> SetSellerHistoryAsync(Guid adminId, string id, bool keep, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, MatchOutcome.Ok);
        var outcome = await sellers.SetSellerHistoryAsync(id, keep, ct);
        if (outcome == MatchOutcome.Ok) await Record(adminId, AdminActions.SellerHistory, "seller", id, JsonSerializer.Serialize(new { keep }), ct);
        return (GuardResult.Ok, outcome);
    }

    public async Task<(GuardResult Guard, MatchOutcome Outcome)> SetSellerNoteAsync(Guid adminId, string id, string? note, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, MatchOutcome.Ok);
        var outcome = await sellers.SetSellerNoteAsync(id, note, ct);
        // The audit entry says that the note changed and how long it is, not what it says.
        if (outcome == MatchOutcome.Ok) await Record(adminId, AdminActions.SellerNote, "seller", id, JsonSerializer.Serialize(new { length = note?.Trim().Length ?? 0 }), ct);
        return (GuardResult.Ok, outcome);
    }

    public async Task<GuardResult> RetractPricePointAsync(Guid adminId, long id, string? password, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return GuardResult.WrongPassword;
        if (!await sellers.RetractPricePointAsync(id, ct)) return GuardResult.NotFound;
        await Record(adminId, AdminActions.PointRetract, "price_point", id.ToString(), null, ct);
        return GuardResult.Ok;
    }

    public Task<FragranceOffers?> GetOffersAsync(string fragranceId, CancellationToken ct) => sellers.GetOffersAsync(fragranceId, ct);

    public async Task<OfferResult> SaveOfferAsync(Guid adminId, OfferInput input, CancellationToken ct)
    {
        var result = await sellers.SaveOfferAsync(input, ct);
        if (result.Ok) await Record(adminId, AdminActions.OfferSave, "offer", result.Id!, JsonSerializer.Serialize(new { input.VariantId, input.SellerId, input.Price, input.SizeMl }), ct);
        return result;
    }

    public async Task<bool> RemoveOfferAsync(Guid adminId, string offerId, CancellationToken ct)
    {
        if (!await sellers.RemoveOfferAsync(offerId, ct)) return false;
        await Record(adminId, AdminActions.OfferRemove, "offer", offerId, null, ct);
        return true;
    }

    public Task<PageOf<ReviewRow>> ListReviewAsync(string status, int page, CancellationToken ct) => review.ListAsync(status, page, 25, ct);

    public async Task<ReviewOutcome> SetReviewStatusAsync(Guid adminId, string id, string target, CancellationToken ct)
    {
        var outcome = await review.SetStatusAsync(id, target, ct);
        if (outcome == ReviewOutcome.Ok) await Record(adminId, AdminActions.CatalogReviewStatus, "fragrance", id, JsonSerializer.Serialize(new { target }), ct);
        return outcome;
    }

    public async Task<ReviewOutcome> MergeFragrancesAsync(Guid adminId, string duplicateId, string targetId, CancellationToken ct)
    {
        var outcome = await review.MergeAsync(duplicateId, targetId, ct);
        if (outcome == ReviewOutcome.Ok) await Record(adminId, AdminActions.CatalogMerge, "fragrance", duplicateId, JsonSerializer.Serialize(new { into = targetId }), ct);
        return outcome;
    }

    public Task<PageOf<ModerationRow>> ListModerationAsync(string view, int page, CancellationToken ct) => community.ListAsync(view, page, 25, ct);

    /// <summary>Taking content away (reject, hide) asks for the admin's password again; approve and restore do not.</summary>
    public async Task<(GuardResult Guard, ModerationOutcome Outcome)> ModerateAsync(Guid adminId, Guid id, string action, string? reason, string? password, CancellationToken ct)
    {
        if (ModerationActions.Removes(action) && !await users.VerifyPasswordAsync(adminId, password, ct)) return (GuardResult.WrongPassword, ModerationOutcome.Ok);
        var outcome = await community.DecideAsync(id, action, reason, ct);
        if (outcome == ModerationOutcome.Ok) await Record(adminId, AdminActions.CommunityModerate, "review", id.ToString(), JsonSerializer.Serialize(new { action, reason }), ct);
        return (GuardResult.Ok, outcome);
    }

    public Task<QualityReport> CatalogQualityAsync(CancellationToken ct) => quality.ReportAsync(ct);

    public Task<PageOf<AdminUserRow>> SearchUsersAsync(string? query, int page, CancellationToken ct) => users.SearchAsync(query, page, 25, ct);

    /// <summary>Looking at one user is recorded too: admins can see e-mail addresses.</summary>
    public async Task<AdminUserDetail?> GetUserAsync(Guid adminId, Guid userId, CancellationToken ct)
    {
        if (await users.GetAsync(userId, ct) is not { } user) return null;
        await Record(adminId, AdminActions.UserView, "user", userId.ToString(), null, ct);
        return new AdminUserDetail(user, await billing.GetUserPlanAsync(userId, ct), await referrals.GetUserAsync(userId, ct));
    }

    public Task<GuardResult> LockAsync(Guid adminId, Guid userId, string? password, CancellationToken ct) =>
        ProtectedChangeAsync(adminId, userId, password, AdminActions.UserLock, users.LockAsync, ct);

    public Task<GuardResult> UnlockAsync(Guid adminId, Guid userId, string? password, CancellationToken ct) =>
        ProtectedChangeAsync(adminId, userId, password, AdminActions.UserUnlock, users.UnlockAsync, ct);

    public Task<GuardResult> SignOutAsync(Guid adminId, Guid userId, string? password, CancellationToken ct) =>
        ProtectedChangeAsync(adminId, userId, password, AdminActions.UserSignOut, users.SignOutEverywhereAsync, ct);

    public Task<GuardResult> ResetTwoFactorAsync(Guid adminId, Guid userId, string? password, CancellationToken ct) =>
        ProtectedChangeAsync(adminId, userId, password, AdminActions.UserResetTwoFactor, users.ResetTwoFactorAsync, ct);

    // Order matters: the password is checked first (and counts towards lockout), then who the target is, then the change.
    private async Task<GuardResult> ProtectedChangeAsync(
        Guid adminId, Guid userId, string? password, string action, Func<Guid, CancellationToken, Task<bool>> change, CancellationToken ct)
    {
        if (!await users.VerifyPasswordAsync(adminId, password, ct)) return GuardResult.WrongPassword;
        if (userId == adminId || await users.IsAdminAsync(userId, ct)) return GuardResult.Protected;
        if (!await change(userId, ct)) return GuardResult.NotFound;
        await Record(adminId, action, "user", userId.ToString(), null, ct);
        return GuardResult.Ok;
    }

    public async Task<PageOf<AdminActionRow>> ListAuditAsync(int page, CancellationToken ct)
    {
        var p = await audit.ListAsync(page, 25, ct);
        return new PageOf<AdminActionRow>(
            p.Items.Select(a => new AdminActionRow(a.Id, a.At, a.AdminId, a.Action, a.TargetType, a.TargetId, a.Detail)).ToList(), p.Page, p.PageSize, p.Total);
    }

    private Task Record(Guid adminId, string action, string type, string target, string? detail, CancellationToken ct) =>
        audit.WriteAsync(new AdminAction
        {
            Id = Guid.NewGuid(), At = clock.GetUtcNow(), AdminId = adminId, Action = action, TargetType = type, TargetId = target,
            Detail = detail is { Length: > 2000 } ? detail[..2000] : detail,
        }, ct);
}
