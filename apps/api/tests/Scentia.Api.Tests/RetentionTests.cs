using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scentia.Api.Tests.Support;
using Scentia.Contracts;
using Scentia.Identity.Domain;
using Scentia.Identity.Infrastructure;
using Scentia.Library.Domain;
using Scentia.Library.Infrastructure;

namespace Scentia.Api.Tests;

public sealed class RetentionTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Expired_data_is_removed_and_recent_data_is_kept()
    {
        var now = DateTimeOffset.UtcNow;
        var userId = Guid.NewGuid();
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var library = scope.ServiceProvider.GetRequiredService<LibraryDb>();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        library.SearchHistory.AddRange(
            new SearchHistoryEntry { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now.AddMonths(-13) },
            new SearchHistoryEntry { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now.AddDays(-5) });
        library.AnonymousUsage.AddRange(
            new AnonymousUsage { Key = "old-" + userId, Day = today.AddDays(-3), Count = 1 },
            new AnonymousUsage { Key = "new-" + userId, Day = today, Count = 1 });
        library.UsageCounters.AddRange(
            new UsageCounter { UserId = userId, Day = today.AddDays(-90), Count = 1 },
            new UsageCounter { UserId = userId, Day = today.AddDays(-2), Count = 1 });
        identity.AuditEvents.AddRange(
            new AuditEvent { Id = Guid.NewGuid(), At = now.AddMonths(-13), Type = "login_succeeded", UserId = userId, IpAddress = "203.0.113.1", UserAgent = "old" },
            new AuditEvent { Id = Guid.NewGuid(), At = now.AddMonths(-25), Type = "login_succeeded", UserId = userId },
            new AuditEvent { Id = Guid.NewGuid(), At = now.AddDays(-1), Type = "login_succeeded", UserId = userId, IpAddress = "203.0.113.2", UserAgent = "new" });
        await library.SaveChangesAsync();
        await identity.SaveChangesAsync();

        foreach (var task in scope.ServiceProvider.GetServices<IRetentionTask>())
        {
            await task.RunAsync(now, CancellationToken.None);
        }

        Assert.Single(await library.SearchHistory.Where(h => h.UserId == userId).ToListAsync());
        Assert.Equal(["new-" + userId], await library.AnonymousUsage.Where(a => a.Key.EndsWith(userId.ToString())).Select(a => a.Key).ToListAsync());
        Assert.Single(await library.UsageCounters.Where(c => c.UserId == userId).ToListAsync());

        var events = await identity.AuditEvents.AsNoTracking().Where(e => e.UserId == userId).OrderBy(e => e.At).ToListAsync();
        Assert.Equal(2, events.Count); // the 25-month-old one is gone
        Assert.Null(events[0].IpAddress); // 13 months old: kept, but without IP and browser
        Assert.Null(events[0].UserAgent);
        Assert.Equal("203.0.113.2", events[1].IpAddress);

        // Safe to run twice.
        foreach (var task in scope.ServiceProvider.GetServices<IRetentionTask>())
        {
            Assert.Equal(0, await task.RunAsync(now, CancellationToken.None));
        }
    }

    [Fact]
    public void Every_module_with_personal_data_over_time_registers_a_task()
    {
        using var scope = api.Factory.Services.CreateScope();
        var names = scope.ServiceProvider.GetServices<IRetentionTask>().Select(t => t.Name).ToList();
        Assert.Contains("library", names);
        Assert.Contains("identity", names);
    }
}
