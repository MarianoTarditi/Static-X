namespace BLL.DTOs.Students;

/// <summary>Lists the routines of one student ordered by name; empty when none is published.</summary>
public sealed class RoutineListResponse
{
    public RoutineListResponse(IReadOnlyList<RoutineSummaryResponse> routines)
    {
        Routines = routines;
    }

    public IReadOnlyList<RoutineSummaryResponse> Routines { get; }
}
