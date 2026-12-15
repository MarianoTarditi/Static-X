using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed class FeeReminderSimulationWorkerTests
{
    [Fact]
    public async Task ScheduledReminderSimulation_EmptyOptInCompletesWithoutCreatingAScope()
    {
        using var worker = new FeeReminderSimulationWorker(new RejectScopes(), TimeProvider.System,
            NullLogger<FeeReminderSimulationWorker>.Instance, new ConfigurationBuilder().Build());
        await worker.StartAsync(default);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(3));
    }

    private sealed class RejectScopes : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("No scope should be created without opt-in.");
    }
}
