namespace Entity;

public sealed class ClassBookingProjection
{
    public Guid ClassId { get; }
    public string Name { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset EndsAt { get; }
    public string? Room { get; }

    public ClassBookingProjection(Guid classId, string name, DateTimeOffset startsAt, DateTimeOffset endsAt, string? room)
    {
        ClassId = classId;
        Name = name;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Room = room;
    }
}
