namespace Entity;

public sealed class RoutineAiSuggestion
{
    public Guid Id { get; set; }
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public string RequestedById { get; set; } = string.Empty;
    public RoutineAiSuggestionState State { get; set; }
    public string BriefJson { get; set; } = string.Empty;
    public string DraftJson { get; set; } = string.Empty;
    public string Generator { get; set; } = string.Empty;
    public string? Model { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? AppliedRoutineRevision { get; set; }
}
