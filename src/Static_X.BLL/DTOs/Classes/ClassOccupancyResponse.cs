namespace BLL.DTOs.Classes;

public sealed class ClassOccupancyResponse
{
    public ClassOccupancyResponse(int capacity, int activeReservationCount, int availableSeats, bool isCancelled)
    {
        Capacity = capacity;
        ActiveReservationCount = activeReservationCount;
        AvailableSeats = availableSeats;
        IsCancelled = isCancelled;
    }

    public int Capacity { get; }
    public int ActiveReservationCount { get; }
    public int AvailableSeats { get; }
    public bool IsCancelled { get; }
}
