namespace Scentia.Contracts;

/// <summary>A photo candidate with the licence facts that must be shown next to it.</summary>
public sealed record StagingPhoto(string Url, string Licence, string? Author, string? SourceUrl);

/// <summary>One record from an open source, waiting for an admin. Nothing in it is a person's data.</summary>
public sealed record StagingRow(
    Guid Id, string Name, string Brand, int? Year, string Source, string SourceId, string? Url, string Licence, string? Author,
    DateTimeOffset RetrievedAt, StagingPhoto? Photo, string Status, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? FragranceId);

public sealed record StagingPage(IReadOnlyList<StagingRow> Items, int Page, int PageSize, int Total, int Pending);

public enum StagingOutcome { Ok, NotFound, Conflict }

public sealed record StagingDecision(StagingOutcome Outcome, string? FragranceId);

/// <summary>Implemented by Catalog: the review queue for records imported from open sources (design 2026-12-20-open-data-catalog-growth).</summary>
public interface ICatalogStaging
{
    /// <summary>Status is <c>pending</c>, <c>approved</c> or <c>rejected</c>; null means all.</summary>
    Task<StagingPage> ListAsync(string? status, int page, int pageSize, CancellationToken ct);

    /// <summary>Turns a pending row into an unreviewed catalog fragrance with provenance (and photo attribution when it has a photo).</summary>
    Task<StagingDecision> ApproveAsync(Guid id, Guid adminId, CancellationToken ct);

    /// <summary>Rejects a pending row. The row stays as rejection memory so the next import does not bring it back.</summary>
    Task<StagingDecision> RejectAsync(Guid id, Guid adminId, CancellationToken ct);
}
