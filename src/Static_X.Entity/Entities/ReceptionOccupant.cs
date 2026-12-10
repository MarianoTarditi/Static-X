namespace Entity;

public sealed class ReceptionOccupant
{
    public long VisitId { get; init; }
    public int StudentId { get; init; }
    public string StudentName { get; init; } = string.Empty;
    public DateTimeOffset EnteredAt { get; init; }
}
