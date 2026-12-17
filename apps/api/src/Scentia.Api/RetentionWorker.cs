using Scentia.Contracts;

namespace Scentia.Api;

/// <summary>
/// Runs every module's <see cref="IRetentionTask"/> once a day (first run five minutes after start). One failing task never
/// stops the others. Tasks are idempotent, so two API instances running at once do no harm. <c>Retention:Enabled=false</c> turns it off.
/// </summary>
public sealed class RetentionWorker(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock, ILogger<RetentionWorker> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Retention:Enabled", true))
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(24), clock);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        foreach (var task in scope.ServiceProvider.GetServices<IRetentionTask>())
        {
            try
            {
                var touched = await task.RunAsync(clock.GetUtcNow(), cancellationToken);
                log.LogInformation("Retention task {Task} touched {Rows} rows", task.Name, touched);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Retention task {Task} failed", task.Name);
            }
        }
    }
}
