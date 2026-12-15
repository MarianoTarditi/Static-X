using BLL.Services.Interfaces;

namespace Static_X.API.Integrations;

/// <summary>Acknowledges a synthetic delivery without a destination or network dependency.</summary>
public sealed class LocalFeeReminderDeliverySimulator : IFeeReminderDeliverySimulator
{
    public Task SimulateAsync(long simulationId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(simulationId);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
