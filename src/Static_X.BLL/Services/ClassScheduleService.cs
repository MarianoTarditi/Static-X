using System.Globalization;
using AutoMapper;
using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates class write inputs and maps the persisted occurrence.</summary>
public sealed class ClassScheduleService : IClassScheduleService
{
    private readonly IClassScheduleRepository repository;
    private readonly IMapper mapper;

    /// <summary>Receives the class persistence and response mapping dependencies.</summary>
    public ClassScheduleService(IClassScheduleRepository repository, IMapper mapper)
    {
        this.repository = repository;
        this.mapper = mapper;
    }

    /// <summary>Schedules one occurrence from validated class settings.</summary>
    public Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)> ScheduleAsync(int gymId, string actorId,
        Guid membershipRevision, ClassScheduleRequest request, CancellationToken cancellationToken) =>
        WriteAsync(gymId, actorId, membershipRevision, null, null, Validate(request), cancellationToken);

    /// <summary>Replaces the occurrence settings at the supplied revision.</summary>
    public Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)> RescheduleAsync(int gymId, string actorId,
        Guid membershipRevision, Guid id, Guid expectedRevision, ClassScheduleRequest request, CancellationToken cancellationToken) =>
        WriteAsync(gymId, actorId, membershipRevision, id, expectedRevision, Validate(request), cancellationToken);

    /// <summary>Cancels the occurrence without replacing its scheduled settings.</summary>
    public Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)> CancelAsync(int gymId, string actorId,
        Guid membershipRevision, Guid id, Guid expectedRevision, CancellationToken cancellationToken) =>
        WriteAsync(gymId, actorId, membershipRevision, id, expectedRevision, null, cancellationToken);

    /// <summary>Validates the trusted scope and target, then maps the result of the atomic write.</summary>
    private async Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)> WriteAsync(int gymId, string actorId,
        Guid membershipRevision, Guid? id, Guid? expectedRevision, GymClassSession? changes, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || membershipRevision == Guid.Empty)
            return (ClassScheduleWriteStatus.Forbidden, null);
        if (id == Guid.Empty || expectedRevision == Guid.Empty)
            throw new ArgumentException("The class identifier and revision must be non-empty.");

        var (status, session) = await repository.WriteAsync(gymId, actorId, membershipRevision, id, expectedRevision, changes, cancellationToken);
        return (status, session is null ? null : mapper.Map<ClassScheduleResponse>(session));
    }

    /// <summary>Validates bounded schedule settings and normalizes optional text and UTC instants.</summary>
    private static GymClassSession Validate(ClassScheduleRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Name is not { Length: <= 120 } || string.IsNullOrWhiteSpace(request.Name) ||
            request.Room is { Length: > 120 } || request.TrainerAccountId is not { Length: <= 450 } ||
            string.IsNullOrWhiteSpace(request.TrainerAccountId) || request.TrainerAccountId != request.TrainerAccountId.Trim() ||
            request.Capacity is < 1 or > 10_000 || !TryParseInstant(request.StartsAt, out var startsAt) ||
            !TryParseInstant(request.EndsAt, out var endsAt) || endsAt <= startsAt || endsAt - startsAt > TimeSpan.FromDays(1))
            throw new ArgumentException("The class settings are invalid.", nameof(request));

        return new GymClassSession
        {
            Name = request.Name.Trim(),
            TrainerAccountId = request.TrainerAccountId,
            StartsAt = startsAt.ToUniversalTime(),
            EndsAt = endsAt.ToUniversalTime(),
            Capacity = request.Capacity,
            Room = string.IsNullOrWhiteSpace(request.Room) ? null : request.Room.Trim()
        };
    }

    /// <summary>Parses a bounded ISO timestamp only when a UTC marker or numeric offset is explicit.</summary>
    private static bool TryParseInstant(string? value, out DateTimeOffset instant)
    {
        instant = default;
        return value is { Length: >= 20 and <= 33 } &&
            (value.EndsWith('Z') || (value[^6] is '+' or '-' && value[^3] == ':')) &&
            DateTimeOffset.TryParseExact(value, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out instant);
    }
}
