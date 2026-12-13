namespace BLL.DTOs.Students;

/// <summary>Contains completed exercise positions by routine day for one business date.</summary>
public sealed class RoutineProgressResponse
{
    public RoutineProgressResponse(DateOnly businessDate, IReadOnlyDictionary<int, int[]> completedByDay)
    {
        BusinessDate = businessDate;
        CompletedByDay = completedByDay;
    }

    public DateOnly BusinessDate { get; }
    public IReadOnlyDictionary<int, int[]> CompletedByDay { get; }
}
