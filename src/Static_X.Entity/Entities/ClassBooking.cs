namespace Entity;

public sealed class ClassBooking
{
    public ClassBooking() { }

    public Guid Id { get; set; }
    public int GymId { get; set; }
    public Guid ClassId { get; set; }
    public int StudentId { get; set; }
    public DateTimeOffset ReservedAt { get; set; }
    public DateTimeOffset? ReleasedAt { get; set; }
}
