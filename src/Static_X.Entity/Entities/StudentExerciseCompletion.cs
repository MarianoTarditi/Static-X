namespace Entity;

public sealed class StudentExerciseCompletion
{
    public int StudentId { get; init; }
    public int RoutineId { get; init; }
    public Guid RoutineRevision { get; init; }
    public DateOnly BusinessDate { get; init; }
    public int DayPosition { get; init; }
    public int ExercisePosition { get; init; }
}
