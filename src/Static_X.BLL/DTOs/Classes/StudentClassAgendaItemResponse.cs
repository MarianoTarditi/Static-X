namespace BLL.DTOs.Classes;

public sealed class StudentClassAgendaItemResponse
{
    public StudentClassAgendaItemResponse(Guid id, string name, DateTimeOffset startsAt, DateTimeOffset endsAt, int capacity, string? room, int availableSeats)
    {
        Id = id;
        Name = name;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Capacity = capacity;
        Room = room;
        AvailableSeats = availableSeats;
    }

    public Guid Id { get; }
    public string Name { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset EndsAt { get; }
    public int Capacity { get; }
    public string? Room { get; }
    public int AvailableSeats { get; }
}
