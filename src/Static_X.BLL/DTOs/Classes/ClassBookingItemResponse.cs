namespace BLL.DTOs.Classes;

public sealed class ClassBookingItemResponse
{
    public Guid ClassId { get; }
    public string Name { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset EndsAt { get; }
    public string? Room { get; }

    public ClassBookingItemResponse(Guid classId, string name, DateTimeOffset startsAt, DateTimeOffset endsAt, string? room)
    {
        ClassId = classId;
        Name = name;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Room = room;
    }
}
