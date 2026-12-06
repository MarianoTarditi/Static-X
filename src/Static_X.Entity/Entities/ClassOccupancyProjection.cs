namespace Entity;

public sealed class ClassOccupancyProjection
{
    public ClassOccupancyProjection(int capacity, int activeReservationCount, bool isCancelled)
    {
        Capacity = capacity;
        ActiveReservationCount = activeReservationCount;
        IsCancelled = isCancelled;
    }

    public int Capacity { get; }
    public int ActiveReservationCount { get; }
    public bool IsCancelled { get; }
}
