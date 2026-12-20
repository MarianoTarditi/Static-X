namespace Entity;

public sealed class StudentRoutine
{
    public StudentRoutine() { }

    public int Id { get; set; }
    public int StudentId { get; set; }
    public Guid Revision { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Instructions { get; set; }
    public DateOnly? ReviewOn { get; set; }
    public List<StudentRoutineDay> Days { get; set; } = new();
}
