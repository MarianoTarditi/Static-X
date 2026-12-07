namespace BLL.Services.Interfaces;

public interface IClassWaitlistNoticeProcessor
{
    Task<int> ProcessAsync(int gymId, int limit, CancellationToken cancellationToken);
}
