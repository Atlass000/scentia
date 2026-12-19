namespace Scentia.Contracts;

// The only thing modules share: small interfaces and records, no logic and no dependencies.
// A module may reference Scentia.Contracts but never another module.

/// <summary>A module that keeps personal data about a user implements this, so account deletion cannot forget it (GDPR/KVKK).</summary>
public interface IUserDataEraser
{
    string Name { get; }

    /// <summary>Deletes everything the module holds about the user. Must be safe to run twice.</summary>
    Task EraseAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>A module that keeps personal data about a user implements this, so "download my data" is complete.</summary>
public interface IUserDataExporter
{
    string Name { get; }

    /// <summary>Everything the module holds about the user, as plain data that serialises to JSON.</summary>
    Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record FragranceSummary(string Id, string Name, string House, string? Family = null, string? HouseSlug = null);

/// <summary>Implemented by Catalog: published fragrances by id.</summary>
public interface IFragranceLookup
{
    /// <summary>Only published fragrances are returned; unknown or hidden ids are simply missing from the result.</summary>
    Task<IReadOnlyDictionary<string, FragranceSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken);
}

/// <summary>What a plan allows. <see cref="int.MaxValue"/> means unlimited.</summary>
public sealed record PlanLimits(string Code, int DailySearches, int MonthlySearches, int Favorites);

/// <summary>Implemented by Billing: the limits of the paid plan a user currently has, or null when the user has none.</summary>
public interface IPaidPlanSource
{
    Task<PlanLimits?> GetAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Implemented by Referrals: a plan the user has been given for a while (for example an invite reward), or null.</summary>
public interface IPlanGrantSource
{
    /// <summary>The plan code ("essential" or "premium") a grant gives right now, or null when there is none.</summary>
    Task<string?> GetGrantedPlanAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Implemented by Identity: how old an account is.</summary>
public interface IAccountAge
{
    Task<DateTimeOffset?> GetCreatedAtAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Implemented by Identity: creation time of many accounts at once. Accounts that no longer exist, or that an admin locked, are missing from the result.</summary>
public interface IAccountAges
{
    Task<IReadOnlyDictionary<Guid, DateTimeOffset>> GetCreatedAtAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>One "somebody saved this fragrance" event. The user id is for counting distinct people inside a job and must never be stored or shown.</summary>
public sealed record SaveEvent(Guid UserId, string FragranceId, DateTimeOffset SavedAt);

/// <summary>Implemented by Library: favorites saved since a point in time, for rankings (F6).</summary>
public interface IFavoriteStats
{
    Task<IReadOnlyList<SaveEvent>> GetSavesSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);
}

/// <summary>Implemented by modules that react to a finished search (Referrals pays out invite rewards). A failure here never breaks the search.</summary>
public interface ISearchCompletedListener
{
    Task OnSearchCompletedAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Which plan a user is on: the paid plan from <see cref="IPaidPlanSource"/> when there is one, otherwise Free.</summary>
public interface IUserPlan
{
    Task<PlanLimits> GetAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// The outcome of asking whether a search may run. Carries what is needed to refund it. For a visitor without an account,
/// <see cref="VisitorToken"/> is the new value of the visitor-allowance cookie: write it only after the search succeeded,
/// so a failed search leaves the visitor's monthly count unchanged.
/// </summary>
public sealed record SearchAdmission(
    bool Allowed,
    string? DenyReason,
    DateTimeOffset? ResetsAt,
    int RemainingToday,
    int? RemainingThisMonth,
    bool Anonymous,
    Guid? UserId,
    string? AnonymousKey,
    DateOnly Day,
    string? VisitorToken = null,
    DateTimeOffset? VisitorTokenExpires = null);

/// <summary>The cookie that carries a visitor's monthly search count (protected value, no identifier).</summary>
public static class VisitorAllowanceCookie
{
    /// <summary><c>__Host-</c>: Secure, Path=/ and no Domain are required by the browser.</summary>
    public const string Name = "__Host-scentia-visitor";
}

/// <summary>Implemented by Library, called by Catalog around every search: plan limits, history.</summary>
public interface ISearchGate
{
    /// <param name="visitorToken">The visitor-allowance cookie value for a visitor without an account; ignored for users.</param>
    Task<SearchAdmission> AdmitAsync(Guid? userId, string? clientAddress, string? visitorToken, CancellationToken cancellationToken);

    Task CompleteAsync(SearchAdmission admission, IReadOnlyList<string> noteIds, string preference, IReadOnlyList<string> resultIds, CancellationToken cancellationToken);

    /// <summary>The search failed on our side: give the count back.</summary>
    Task RefundAsync(SearchAdmission admission, CancellationToken cancellationToken);
}

/// <summary>
/// A scheduled cleanup a module owns (data kept only as long as <c>docs/DATA_PRIVACY.md</c> says). Must be safe to run
/// twice and at the same time on two instances; the API runs every registered task once a day.
/// </summary>
public interface IRetentionTask
{
    string Name { get; }

    /// <summary>Deletes or erases what has expired at <paramref name="now"/>. Returns how many rows were touched.</summary>
    Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Implemented by Library: the fragrance ids a user saved (newest first, at most <c>max</c>). Used for "For you" recommendations.</summary>
public interface IFavoriteSource
{
    Task<IReadOnlyList<string>> GetFavoriteIdsAsync(Guid userId, int max, CancellationToken cancellationToken);
}

/// <summary>Implemented by Catalog: the fixed list of note and scent-family ids, so other modules can validate ids without referencing Catalog.</summary>
public interface INoteVocabulary
{
    bool IsNote(string id);

    bool IsFamily(string id);
}

/// <summary>What a user said they like and avoid (their stored taste profile). Ids come from the fixed note and family vocabulary.</summary>
public sealed record TastePreferences(
    IReadOnlyList<string> LikedNotes, IReadOnlyList<string> AvoidedNotes, IReadOnlyList<string> LikedFamilies,
    string? Strength, IReadOnlyList<string> Seasons);

/// <summary>Implemented by Library: the stored taste profile of a user, or null when there is none. Readable after a plan downgrade.</summary>
public interface ITasteSource
{
    Task<TastePreferences?> GetAsync(Guid userId, CancellationToken cancellationToken);
}
