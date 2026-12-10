namespace Entity;

public sealed class ClassAttendance
{
    public ClassAttendance() { }

    public int GymId { get; set; }
    public Guid ClassId { get; set; }
    public int StudentId { get; set; }
    public bool Present { get; set; }
    public DateTimeOffset MarkedAt { get; set; }
    public string MarkedBy { get; set; } = string.Empty;
}
