namespace BLL.DTOs.Classes;

public sealed class ClassScheduleResponse
{
    public ClassScheduleResponse(Guid id, string name, string trainerAccountId, DateTimeOffset startsAt, DateTimeOffset endsAt,
        int capacity, string? room, bool isCancelled, Guid revision)
    {
        Id = id;
        Name = name;
        TrainerAccountId = trainerAccountId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Capacity = capacity;
        Room = room;
        IsCancelled = isCancelled;
        Revision = revision;
    }

    public Guid Id { get; }
    public string Name { get; }
    public string TrainerAccountId { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset EndsAt { get; }
    public int Capacity { get; }
    public string? Room { get; }
    public bool IsCancelled { get; }
    public Guid Revision { get; }
}
