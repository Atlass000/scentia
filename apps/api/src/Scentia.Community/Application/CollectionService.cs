using Microsoft.Extensions.Options;
using Scentia.Community.Domain;
using Scentia.Contracts;

namespace Scentia.Community.Application;

public enum CollectionOutcome { Ok, NotFound, InvalidName, InvalidDescription, LimitReached, NeedsNickname, AccountTooNew, Hidden, UnknownFragrance, Full }

public sealed record CollectionSummaryView(Guid Id, string Name, string Description, bool IsPublic, bool Held, bool Hidden, string? Reason, int Items);

public sealed record CollectionItemView(string Id, string Name, string House);

public sealed record CollectionView(Guid Id, string Name, string Description, bool IsPublic, bool Held, bool Hidden, string? Reason, IReadOnlyList<CollectionItemView> Items);

/// <summary>What anyone sees of a public collection: the owner's nickname only.</summary>
public sealed record PublicCollectionView(Guid Id, string Name, string Description, string Owner, IReadOnlyList<CollectionItemView> Items);

public sealed class CollectionService(ICommunityStore store, IFragranceLookup catalog, IUserPlan plans, IAccountAge ages, IOptions<CommunityOptions> options, TimeProvider clock)
{
    public async Task<IReadOnlyList<CollectionSummaryView>> ListMineAsync(Guid userId, CancellationToken ct) =>
        (await store.ListCollectionsAsync(userId, ct)).Select(r => new CollectionSummaryView(r.Collection.Id, r.Collection.Name, r.Collection.Description, r.Collection.IsPublic, r.Collection.Held, r.Collection.Hidden, r.Collection.Reason, r.Items)).ToList();

    public async Task<(CollectionOutcome Outcome, Guid? Id)> CreateAsync(Guid userId, string? name, string? description, bool isPublic, CancellationToken ct)
    {
        if (Check(name, description, out var cleanName, out var cleanDescription) is { } bad) return (bad, null);
        if (isPublic && await PublicProblem(userId, ct) is { } problem) return (problem, null);
        var limit = CollectionRules.LimitFor((await plans.GetAsync(userId, ct)).Code);
        if (await store.CountCollectionsAsync(userId, ct) >= limit) return (CollectionOutcome.LimitReached, null);

        var now = clock.GetUtcNow();
        var collection = new Collection { Id = Guid.NewGuid(), UserId = userId, Name = cleanName, Description = cleanDescription, IsPublic = isPublic, CreatedAt = now, UpdatedAt = now };
        collection.Held = isPublic && await MustHoldAsync(userId, null, ct);
        collection.Reason = null;
        await store.SaveCollectionAsync(collection, true, ct);
        return (CollectionOutcome.Ok, collection.Id);
    }

    public async Task<CollectionOutcome> UpdateAsync(Guid userId, Guid id, string? name, string? description, bool isPublic, CancellationToken ct)
    {
        if (await Owned(userId, id, ct) is not { } collection) return CollectionOutcome.NotFound;
        if (collection.Hidden) return CollectionOutcome.Hidden;
        if (Check(name, description, out var cleanName, out var cleanDescription) is { } bad) return bad;
        if (isPublic && !collection.IsPublic && await PublicProblem(userId, ct) is { } problem) return problem;

        // Going public, or changing the words of a public collection, goes through the same gate again (like an edited review).
        var textChanged = collection.Name != cleanName || collection.Description != cleanDescription;
        if (isPublic && (!collection.IsPublic || textChanged)) collection.Held = await MustHoldAsync(userId, id, ct);
        else if (!isPublic) collection.Held = false;
        if (isPublic && !collection.IsPublic) collection.Reason = null;
        collection.Name = cleanName;
        collection.Description = cleanDescription;
        collection.IsPublic = isPublic;
        collection.UpdatedAt = clock.GetUtcNow();
        await store.SaveCollectionAsync(collection, false, ct);
        return CollectionOutcome.Ok;
    }

    public Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken ct) => store.DeleteCollectionAsync(userId, id, ct);

    public async Task<CollectionView?> GetMineAsync(Guid userId, Guid id, CancellationToken ct)
    {
        if (await Owned(userId, id, ct) is not { } c) return null;
        return new CollectionView(c.Id, c.Name, c.Description, c.IsPublic, c.Held, c.Hidden, c.Reason, await ItemsAsync(id, ct));
    }

    /// <summary>Private, hidden and unknown collections all answer the same (null), so nobody can probe for them.</summary>
    public async Task<PublicCollectionView?> GetPublicAsync(Guid id, CancellationToken ct)
    {
        if (await store.GetCollectionAsync(id, ct) is not { IsPublic: true, Held: false, Hidden: false } c) return null;
        var owner = (await store.GetNicknameAsync(c.UserId, ct))?.Value ?? "";
        return new PublicCollectionView(c.Id, c.Name, c.Description, owner, await ItemsAsync(id, ct));
    }

    public async Task<CollectionOutcome> AddItemAsync(Guid userId, Guid id, string fragranceId, CancellationToken ct)
    {
        if (await Owned(userId, id, ct) is not { } collection) return CollectionOutcome.NotFound;
        if (collection.Hidden) return CollectionOutcome.Hidden;
        if (!(await catalog.GetSummariesAsync([fragranceId], ct)).ContainsKey(fragranceId)) return CollectionOutcome.UnknownFragrance;
        return await store.AddItemAsync(id, fragranceId, CollectionRules.MaxItems, clock.GetUtcNow(), ct) ? CollectionOutcome.Ok : CollectionOutcome.Full;
    }

    public async Task<bool> RemoveItemAsync(Guid userId, Guid id, string fragranceId, CancellationToken ct)
    {
        if (await Owned(userId, id, ct) is null) return false;
        await store.RemoveItemAsync(id, fragranceId, ct);
        return true;
    }

    private async Task<Collection?> Owned(Guid userId, Guid id, CancellationToken ct) =>
        await store.GetCollectionAsync(id, ct) is { } c && c.UserId == userId ? c : null;

    private async Task<IReadOnlyList<CollectionItemView>> ItemsAsync(Guid id, CancellationToken ct)
    {
        var items = await store.GetItemsAsync(id, ct);
        var summaries = await catalog.GetSummariesAsync(items.Select(i => i.FragranceId).ToList(), ct);
        // A fragrance that was hidden or removed since it was added simply drops out of the list.
        return items.Where(i => summaries.ContainsKey(i.FragranceId)).Select(i => new CollectionItemView(i.FragranceId, summaries[i.FragranceId].Name, summaries[i.FragranceId].House)).ToList();
    }

    /// <summary>The first few public collections and reviews of an account wait for a moderator; after that the owner is trusted.</summary>
    private async Task<bool> MustHoldAsync(Guid userId, Guid? exceptId, CancellationToken ct)
    {
        var approved = await store.CountPublishedReviewsAsync(userId, ct) + await store.CountApprovedPublicCollectionsAsync(userId, exceptId, ct);
        return approved < options.Value.HeldReviews;
    }

    private async Task<CollectionOutcome?> PublicProblem(Guid userId, CancellationToken ct)
    {
        if (await store.GetNicknameAsync(userId, ct) is null) return CollectionOutcome.NeedsNickname;
        var created = await ages.GetCreatedAtAsync(userId, ct);
        return created is null || clock.GetUtcNow() - created.Value < TimeSpan.FromHours(options.Value.MinAccountAgeHours) ? CollectionOutcome.AccountTooNew : null;
    }

    private static CollectionOutcome? Check(string? name, string? description, out string cleanName, out string cleanDescription)
    {
        cleanDescription = "";
        if (ReviewRules.CheckPlain(name, CollectionRules.MinNameLength, CollectionRules.MaxNameLength, out cleanName) != ReviewRules.TextProblem.None) return CollectionOutcome.InvalidName;
        if (!string.IsNullOrWhiteSpace(description)
            && ReviewRules.CheckPlain(description, 1, CollectionRules.MaxDescriptionLength, out cleanDescription) != ReviewRules.TextProblem.None)
        {
            return CollectionOutcome.InvalidDescription;
        }

        return null;
    }
}
