using System.Globalization;
using BLL.Services.Interfaces;

namespace Static_X.API.Integrations;

/// <summary>Runs opted-in reminder evaluations and processes simulated or real reminder delivery when enabled.</summary>
public sealed class FeeReminderSimulationWorker : BackgroundService
{
    private readonly IServiceScopeFactory scopes;
    private readonly TimeProvider clock;
    private readonly ILogger<FeeReminderSimulationWorker> logger;
    private readonly int[] gymIds;
    private readonly bool simulateDelivery;

    public FeeReminderSimulationWorker(IServiceScopeFactory scopes, TimeProvider clock,
        ILogger<FeeReminderSimulationWorker> logger, IConfiguration configuration)
    {
        this.scopes = scopes;
        this.clock = clock;
        this.logger = logger;
        // Real delivery is registered only after FeeReminderDeliveryOptions validation; either switch enables attempt processing.
        simulateDelivery = configuration.GetValue<bool>("FeeReminderSimulations:SimulateDelivery") ||
            string.Equals(configuration[FeeReminderDeliveryOptions.SectionName + ":Enabled"], bool.TrueString, StringComparison.OrdinalIgnoreCase);
        gymIds = configuration.GetSection("FeeReminderSimulations:GymIds").GetChildren().Take(257).Select(section =>
            int.TryParse(section.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
                ? id : throw new InvalidOperationException("FeeReminderSimulations:GymIds requires positive gym identifiers.")).ToArray();
        if (gymIds.Length > 256 || gymIds.Distinct().Count() != gymIds.Length)
            throw new InvalidOperationException("FeeReminderSimulations:GymIds accepts at most 256 distinct gyms.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (gymIds.Length == 0) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var gymId in gymIds)
            {
                if (stoppingToken.IsCancellationRequested) return;
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                    if (!await payments.RunScheduledReminderSimulationsAsync(gymId, stoppingToken))
                        logger.LogWarning("A reminder simulation exceeded the candidate limit for gym {GymId}.", gymId);
                    if (simulateDelivery)
                        await payments.ProcessReminderAttemptsAsync(gymId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception)
                {
                    logger.LogWarning("Reminder simulation sweep failed for gym {GymId}.", gymId);
                }
            }

            try { await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        }
    }
}
