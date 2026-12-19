namespace Scentia.Community.Domain;

/// <summary>One fragrance's published numbers. Aggregates only: no user ids (docs/DATA_PRIVACY.md).</summary>
public sealed class FragranceScore
{
    public string FragranceId { get; set; } = "";
    public int Raters { get; set; }
    public double RatersWeighted { get; set; }

    /// <summary>Null while confidence is "none" ("not enough data").</summary>
    public double? Score { get; set; }

    public string Confidence { get; set; } = ScoreRules.None;
    public int Savers30d { get; set; }
    public int Events7d { get; set; }
    public int EventsPrev28d { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A rating as the scoring sees it. <c>AccountCreatedAt</c> is null when the account no longer exists.</summary>
public sealed record RatingInput(int Stars, DateTimeOffset RatedAt, DateTimeOffset? AccountCreatedAt);

public sealed record ScoreResult(int Raters, double RatersWeighted, double? Score, string Confidence);

/// <summary>
/// The published scoring rules (docs/superpowers/specs/2026-12-19-f6-rankings-trends-design.md). Pure functions, no I/O,
/// so property tests can hammer them. Bayesian average: (C*m + sum(w*stars)) / (C + sum(w)).
/// </summary>
public static class ScoreRules
{
    public const string None = "none";
    public const string Early = "early";
    public const string Fair = "fair";
    public const string Solid = "solid";

    public const double PriorWeight = 10;
    public const double DefaultMean = 3.0;
    public const int BurstWindowHours = 24;
    public const int BurstMinRatings = 10;
    public const double BurstYoungShare = 0.7;
    public const double BurstWeight = 0.2;
    public const int YoungDays = 7;
    public const int NewDays = 30;

    /// <summary>Weight of one rating by the age of the account when it rated; 0 for an account that no longer exists.</summary>
    public static double AgeWeight(RatingInput r)
    {
        if (r.AccountCreatedAt is not { } created)
        {
            return 0;
        }

        var age = r.RatedAt - created;
        return age < TimeSpan.FromDays(YoungDays) ? 0.5 : age < TimeSpan.FromDays(NewDays) ? 0.75 : 1.0;
    }

    public static bool IsYoung(RatingInput r) => r.AccountCreatedAt is { } c && r.RatedAt - c < TimeSpan.FromDays(YoungDays);

    /// <summary>Weighted mean of stars over many ratings (age weights only), the "m" of the formula.</summary>
    public static double SiteMean(IEnumerable<RatingInput> all)
    {
        double sum = 0, weight = 0;
        foreach (var r in all)
        {
            var w = AgeWeight(r);
            sum += w * Math.Clamp(r.Stars, 1, 5);
            weight += w;
        }

        return weight > 0 ? sum / weight : DefaultMean;
    }

    public static string ConfidenceFor(double weightedRaters) =>
        weightedRaters < 5 ? None : weightedRaters < 20 ? Early : weightedRaters < 50 ? Fair : Solid;

    public static ScoreResult Compute(IReadOnlyList<RatingInput> ratings, double siteMean)
    {
        var m = double.IsFinite(siteMean) ? Math.Clamp(siteMean, 1, 5) : DefaultMean;
        var weights = Weights(ratings);
        double weighted = 0, sum = 0;
        for (var i = 0; i < ratings.Count; i++)
        {
            weighted += weights[i];
            sum += weights[i] * Math.Clamp(ratings[i].Stars, 1, 5);
        }

        var confidence = ConfidenceFor(weighted);
        double? score = confidence == None ? null : (PriorWeight * m + sum) / (PriorWeight + weighted);
        return new ScoreResult(ratings.Count, weighted, score, confidence);
    }

    /// <summary>
    /// Age weights, then the burst brake: when more than 10 ratings of this fragrance land within 24 hours and more than
    /// 70 percent of them come from accounts under 7 days old, the young-account ratings of that window weigh 0.2.
    /// </summary>
    public static double[] Weights(IReadOnlyList<RatingInput> ratings)
    {
        var weights = ratings.Select(AgeWeight).ToArray();
        var order = Enumerable.Range(0, ratings.Count).OrderBy(i => ratings[i].RatedAt).ToArray();
        var window = TimeSpan.FromHours(BurstWindowHours);
        var start = 0;
        var young = 0;
        for (var end = 0; end < order.Length; end++)
        {
            young += IsYoung(ratings[order[end]]) ? 1 : 0;
            while (ratings[order[end]].RatedAt - ratings[order[start]].RatedAt > window)
            {
                young -= IsYoung(ratings[order[start]]) ? 1 : 0;
                start++;
            }

            var count = end - start + 1;
            if (count > BurstMinRatings && young > BurstYoungShare * count)
            {
                for (var k = start; k <= end; k++)
                {
                    var i = order[k];
                    if (IsYoung(ratings[i]) && weights[i] > BurstWeight)
                    {
                        weights[i] = BurstWeight;
                    }
                }
            }
        }

        return weights;
    }
}
