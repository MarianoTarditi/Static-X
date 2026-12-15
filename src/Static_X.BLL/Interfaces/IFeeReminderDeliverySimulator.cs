namespace BLL.Services.Interfaces;

public interface IFeeReminderDeliverySimulator
{
    Task SimulateAsync(long simulationId, CancellationToken cancellationToken);
}
