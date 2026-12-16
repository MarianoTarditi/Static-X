namespace BLL.DTOs.Students;

/// <summary>Contains suggested routine content without a publication revision.</summary>
public sealed class RoutineAiDraftResponse
{
    public RoutineAiDraftResponse(string? title, string? instructions, IReadOnlyList<RoutineDayResponse> days, DateOnly? reviewOn = null)
    {
        Title = title;
        Instructions = instructions;
        Days = days;
        ReviewOn = reviewOn;
    }

    public string? Title { get; }
    public string? Instructions { get; }
    public IReadOnlyList<RoutineDayResponse> Days { get; }
    public DateOnly? ReviewOn { get; }
}
