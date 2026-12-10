using BLL.Services.Interfaces;
using Entity;

namespace Static_X.API.Integrations;

/// <summary>Visits configured gyms and classes fairly in isolated scopes without external delivery.</summary>
public sealed class ClassWaitlistWorker : BackgroundService
{
    private readonly IServiceScopeFactory scopes;
    private readonly TimeProvider clock;
    private readonly ILogger<ClassWaitlistWorker> logger;
    private readonly ClassWaitlistReconciliationSettings settings;

    public ClassWaitlistWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ClassWaitlistWorker> logger,
        ClassWaitlistReconciliationSettings settings)
    {
        this.scopes = scopes;
        this.clock = clock;
        this.logger = logger;
        this.settings = settings;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Empty opt-in must not even resolve a scoped service or touch persistence.
        if (settings.GymIds.Count == 0) return;
        var cursors = new Guid?[settings.GymIds.Count];
        var index = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(1);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var reconciler = scope.ServiceProvider.GetRequiredService<IClassWaitlistReconciler>();
                var gymId = settings.GymIds[index];
                var candidate = await reconciler.ReadNextAsync(gymId, cursors[index], stoppingToken);
                // Advance before writing so a failed class cannot monopolize its gym after rollback.
                cursors[index] = candidate;
                if (candidate is { } classId) await reconciler.ReconcileAsync(gymId, classId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception)
            {
                logger.LogWarning("Class waitlist reconciliation unavailable. Verify database and configuration. Retrying in 30 seconds.");
                delay = TimeSpan.FromSeconds(30);
            }
            index = (index + 1) % settings.GymIds.Count;
            try { await Task.Delay(delay, clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
