namespace Entity;

public sealed class StudentMovement
{
    public long Id { get; set; }
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public StudentMovementKind Kind { get; set; } = null!;
    public DateTimeOffset OccurredAt { get; set; }
    public DateOnly BusinessDate { get; set; }
}
