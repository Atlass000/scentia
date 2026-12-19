using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Community.Domain;
using Scentia.Community.Infrastructure;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

public sealed class ScoreRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private static RatingInput Old(int stars, double hoursAgo = 100) => new(stars, Now.AddHours(-hoursAgo), Now.AddDays(-200));
    private static RatingInput Young(int stars, double hoursAgo) => new(stars, Now.AddHours(-hoursAgo), Now.AddDays(-1));

    [Fact]
    public void Account_age_sets_the_weight()
    {
        Assert.Equal(0.5, ScoreRules.AgeWeight(new RatingInput(5, Now, Now.AddDays(-3))));
        Assert.Equal(0.75, ScoreRules.AgeWeight(new RatingInput(5, Now, Now.AddDays(-10))));
        Assert.Equal(1.0, ScoreRules.AgeWeight(new RatingInput(5, Now, Now.AddDays(-90))));
        Assert.Equal(0, ScoreRules.AgeWeight(new RatingInput(5, Now, null))); // deleted account
    }

    [Theory]
    [InlineData(0, "none")]
    [InlineData(4.9, "none")]
    [InlineData(5, "early")]
    [InlineData(19.9, "early")]
    [InlineData(20, "fair")]
    [InlineData(49.9, "fair")]
    [InlineData(50, "solid")]
    public void Confidence_labels_follow_the_published_thresholds(double weighted, string expected) =>
        Assert.Equal(expected, ScoreRules.ConfidenceFor(weighted));

    [Fact]
    public void Too_few_raters_show_no_score()
    {
        var result = ScoreRules.Compute([Old(5), Old(5), Old(5), Old(5)], 3.2);
        Assert.Null(result.Score);
        Assert.Equal("none", result.Confidence);
        Assert.Equal(4, result.Raters);
    }

    [Fact]
    public void Score_matches_the_bayesian_formula()
    {
        var ratings = Enumerable.Range(0, 10).Select(_ => Old(5)).ToList();
        var result = ScoreRules.Compute(ratings, 3.0);
        Assert.Equal((10 * 3.0 + 50) / (10 + 10.0), result.Score!.Value, 9);
        Assert.Equal("early", result.Confidence);
    }

    [Fact]
    public void A_few_perfect_ratings_stay_close_to_the_site_mean()
    {
        var result = ScoreRules.Compute(Enumerable.Range(0, 5).Select(_ => Old(5)).ToList(), 3.0);
        Assert.InRange(result.Score!.Value, 3.0, 4.0);
    }

    [Fact]
    public void A_burst_of_new_accounts_is_brought_down()
    {
        var burst = Enumerable.Range(0, 20).Select(i => Young(5, i * 0.5)).ToList();
        var weights = ScoreRules.Weights(burst);
        Assert.All(weights, w => Assert.Equal(ScoreRules.BurstWeight, w));

        // Ten young ratings alone are not a burst (more than 10 are needed).
        Assert.All(ScoreRules.Weights(burst.Take(10).ToList()), w => Assert.Equal(0.5, w));
    }

    [Fact]
    public void A_burst_mixed_with_many_old_accounts_is_not_braked()
    {
        var mixed = Enumerable.Range(0, 12).Select(i => Old(4, i)).Concat(Enumerable.Range(0, 4).Select(i => Young(5, i))).ToList();
        Assert.DoesNotContain(ScoreRules.Weights(mixed), w => w == ScoreRules.BurstWeight);
    }

    [Fact]
    public void Ratings_spread_over_days_are_not_a_burst()
    {
        var slow = Enumerable.Range(0, 30).Select(i => Young(5, i * 30)).ToList();
        Assert.All(ScoreRules.Weights(slow), w => Assert.Equal(0.5, w));
    }

    [Fact]
    public void Random_inputs_never_break_the_formula()
    {
        var random = new Random(42);
        for (var run = 0; run < 500; run++)
        {
            var count = random.Next(0, 80);
            var ratings = Enumerable.Range(0, count).Select(_ => new RatingInput(
                random.Next(-2, 9), // out-of-range stars are clamped, never trusted
                Now.AddHours(-random.Next(0, 24 * 40)),
                random.Next(0, 4) == 0 ? null : Now.AddDays(-random.Next(0, 400)))).ToList();
            var mean = random.Next(0, 5) == 0 ? double.NaN : random.NextDouble() * 6;
            var result = ScoreRules.Compute(ratings, mean);
            Assert.True(result.RatersWeighted >= 0 && result.RatersWeighted <= count);
            if (result.Score is { } score)
            {
                Assert.True(double.IsFinite(score) && score >= 1 && score <= 5, $"score {score}");
            }
        }
    }

    [Fact]
    public void Empty_input_is_safe()
    {
        Assert.Equal(3.0, ScoreRules.SiteMean([]));
        var result = ScoreRules.Compute([], 3.0);
        Assert.Null(result.Score);
        Assert.Equal(0, result.RatersWeighted);
    }
}

public sealed class ScoreRefreshTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Refresh_writes_aggregates_only_and_can_run_twice()
    {
        var now = DateTimeOffset.UtcNow;
        var fragrance = "score-test-" + Guid.NewGuid().ToString("N");
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CommunityDb>();
        for (var i = 0; i < 6; i++)
        {
            // Accounts that do not exist weigh 0, so these are ignored.
            db.Ratings.Add(new Rating { UserId = Guid.NewGuid(), FragranceId = fragrance, Stars = 5, CreatedAt = now, UpdatedAt = now });
        }

        await db.SaveChangesAsync();
        var task = scope.ServiceProvider.GetServices<IRetentionTask>().Single(t => t.Name == "community-scores");
        await task.RunAsync(now, CancellationToken.None);
        await task.RunAsync(now, CancellationToken.None);

        var row = await db.Scores.AsNoTracking().SingleAsync(s => s.FragranceId == fragrance);
        Assert.Equal(6, row.Raters);
        Assert.Equal(0, row.RatersWeighted);
        Assert.Null(row.Score);
        Assert.Equal("none", row.Confidence);
        Assert.Equal(6, row.Events7d);
    }

    [Fact]
    public async Task One_member_in_many_public_collections_counts_once()
    {
        var now = DateTimeOffset.UtcNow;
        var fragrance = "once-" + Guid.NewGuid().ToString("N");
        var owner = Guid.NewGuid();
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CommunityDb>();
        for (var i = 0; i < 5; i++)
        {
            var collection = new Collection { Id = Guid.NewGuid(), UserId = owner, Name = "c" + i, Description = "", IsPublic = true, CreatedAt = now, UpdatedAt = now };
            db.Collections.Add(collection);
            db.CollectionItems.Add(new CollectionItem { CollectionId = collection.Id, FragranceId = fragrance, AddedAt = now });
        }

        await db.SaveChangesAsync();
        var task = scope.ServiceProvider.GetServices<IRetentionTask>().Single(t => t.Name == "community-scores");
        await task.RunAsync(now, CancellationToken.None);

        var row = await db.Scores.AsNoTracking().SingleAsync(s => s.FragranceId == fragrance);
        Assert.Equal(1, row.Savers30d);
        Assert.Equal(1, row.Events7d);
    }

    [Fact]
    public async Task Ratings_of_accounts_an_admin_locked_weigh_nothing()
    {
        var open = await TestUsers.SignedInAsync(api);
        var locked = await TestUsers.SignedInAsync(api);
        var now = DateTimeOffset.UtcNow.AddDays(200); // both accounts are old by then
        var fragrance = "locked-" + Guid.NewGuid().ToString("N");
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<Scentia.Identity.Infrastructure.IdentityDb>();
        var row = await identity.Users.SingleAsync(u => u.Id == locked.Id);
        row.LockoutEnd = DateTimeOffset.MaxValue;
        await identity.SaveChangesAsync();

        var db = scope.ServiceProvider.GetRequiredService<CommunityDb>();
        foreach (var user in new[] { open, locked })
        {
            db.Ratings.Add(new Rating { UserId = user.Id, FragranceId = fragrance, Stars = 5, CreatedAt = now, UpdatedAt = now });
        }

        await db.SaveChangesAsync();
        var task = scope.ServiceProvider.GetServices<IRetentionTask>().Single(t => t.Name == "community-scores");
        await task.RunAsync(now, CancellationToken.None);

        var score = await db.Scores.AsNoTracking().SingleAsync(s => s.FragranceId == fragrance);
        Assert.Equal(2, score.Raters);
        Assert.Equal(1, score.RatersWeighted);
    }

    [Fact]
    public async Task A_run_in_small_batches_gives_the_same_scores_as_one_big_batch()
    {
        var now = DateTimeOffset.UtcNow;
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CommunityDb>();
        var random = new Random(7);
        var prefix = "batch-" + Guid.NewGuid().ToString("N")[..8] + "-";
        var owner = Guid.NewGuid();
        for (var f = 0; f < 7; f++)
        {
            var id = prefix + f;
            for (var i = 0; i < 4 + f; i++)
            {
                var at = now.AddDays(-random.Next(0, 40));
                db.Ratings.Add(new Rating { UserId = Guid.NewGuid(), FragranceId = id, Stars = random.Next(1, 6), CreatedAt = at, UpdatedAt = at });
            }
        }

        // One fragrance that is only saved, never rated.
        var savedOnly = prefix + "saved";
        var collection = new Collection { Id = Guid.NewGuid(), UserId = owner, Name = "c", Description = "", IsPublic = true, CreatedAt = now, UpdatedAt = now };
        db.Collections.Add(collection);
        db.CollectionItems.Add(new CollectionItem { CollectionId = collection.Id, FragranceId = savedOnly, AddedAt = now });
        await db.SaveChangesAsync();

        var task = (ScoreRefreshTask)scope.ServiceProvider.GetServices<IRetentionTask>().Single(t => t.Name == "community-scores");
        async Task<List<(string, int, int, double?, string, int, int, int)>> Snapshot() =>
            (await db.Scores.AsNoTracking().OrderBy(s => s.FragranceId).ToListAsync())
                .Select(s => (s.FragranceId, s.Raters, (int)Math.Round(s.RatersWeighted * 1000), s.Score is { } v ? Math.Round(v, 9) : (double?)null, s.Confidence, s.Events7d, s.EventsPrev28d, s.Savers30d)).ToList();

        task.BatchSize = 500;
        await task.RunAsync(now, CancellationToken.None);
        var whole = await Snapshot();
        task.BatchSize = 2;
        await task.RunAsync(now, CancellationToken.None);
        var batched = await Snapshot();

        Assert.True(whole.Count(r => r.Item1.StartsWith(prefix)) == 8);
        Assert.Equal(whole, batched);
    }
}
