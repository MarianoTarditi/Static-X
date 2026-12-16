namespace BLL.DTOs.Students;

/// <summary>Groups a generator's suggested content and optional cost metadata.</summary>
public sealed class RoutineDraftGeneration
{
    public RoutineDraftGeneration(PublishRoutineRequest draft, string generator, string? model = null, int? inputTokens = null, int? outputTokens = null)
    {
        Draft = draft;
        Generator = generator;
        Model = model;
        InputTokens = inputTokens;
        OutputTokens = outputTokens;
    }

    public PublishRoutineRequest Draft { get; }
    public string Generator { get; }
    public string? Model { get; }
    public int? InputTokens { get; }
    public int? OutputTokens { get; }
}
