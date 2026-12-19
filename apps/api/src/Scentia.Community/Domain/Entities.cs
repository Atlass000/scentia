namespace Scentia.Community.Domain;

/// <summary>One star rating (1 to 5) of one user for one fragrance. Changeable and removable by its author.</summary>
public sealed class Rating
{
    public Guid UserId { get; set; }
    public string FragranceId { get; set; } = "";
    public int Stars { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Plain numbers about the ratings of one fragrance.</summary>
public sealed record RatingTotals(int Count, int Sum);

public static class CommunityRules
{
    public const int MinStars = 1;
    public const int MaxStars = 5;

    public static bool ValidStars(int stars) => stars is >= MinStars and <= MaxStars;

    /// <summary>The average is only shown from this many ratings on; below it the page says "not enough ratings yet".</summary>
    public static double? Average(RatingTotals totals, int minimumCount) =>
        totals.Count >= Math.Max(1, minimumCount) ? Math.Round((double)totals.Sum / totals.Count, 1) : null;
}
