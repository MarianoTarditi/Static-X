namespace BLL.Services.Interfaces;

/// <summary>Defines bounded manually invoked dispatch without runtime activation.</summary>
public interface IClassWaitlistDispatchProcessor
{
    Task<int> ProcessAsync(int gymId, int limit, CancellationToken cancellationToken);
}
