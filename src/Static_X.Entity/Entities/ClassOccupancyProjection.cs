namespace Entity;

public sealed class ClassOccupancyProjection
{
    public ClassOccupancyProjection(int capacity, int activeReservationCount, bool isCancelled, int liveOfferCount = 0)
    {
        Capacity = capacity;
        ActiveReservationCount = activeReservationCount;
        IsCancelled = isCancelled;
        LiveOfferCount = liveOfferCount;
    }

    public int Capacity { get; }
    public int ActiveReservationCount { get; }
    public bool IsCancelled { get; }
    public int LiveOfferCount { get; }
}
