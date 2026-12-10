using BLL.DTOs.Classes;
using Entity;

namespace BLL;

/// <summary>Applies Student booking rules to live, locked schedule and coverage facts.</summary>
public sealed partial class ClassScheduleService
{
    /// <summary>Validates selected Student scope and maps a bounded page of upcoming own reservations.</summary>
    public async Task<ClassBookingListResponse?> ReadBookingsAsync(int gymId, string actorId, Guid membershipRevision,
        ClassBookingListRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || membershipRevision == Guid.Empty)
            return null;
        ArgumentNullException.ThrowIfNull(request);
        if (request.Page is < 1 or > 100_000 || request.PageSize is < 1 or > 100)
            throw new ArgumentException("The class booking pagination is invalid.", nameof(request));

        var items = await repository.ReadBookingsAsync(gymId, actorId, membershipRevision,
            (request.Page - 1) * request.PageSize, request.PageSize + 1, cancellationToken);
        return new ClassBookingListResponse(mapper.Map<ClassBookingItemResponse[]>(items.Take(request.PageSize)),
            request.Page, request.PageSize, items.Count > request.PageSize);
    }

    /// <summary>Reserves one seat only with current coverage and before the class starts.</summary>
    public Task<ClassBookingWriteStatus> ReserveAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        CancellationToken cancellationToken) =>
        WriteBookingAsync(gymId, actorId, membershipRevision, classId, release: false, DecideReservation, cancellationToken);

    /// <summary>Releases the Student's own active seat before class start without checking coverage.</summary>
    public Task<ClassBookingWriteStatus> ReleaseAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        CancellationToken cancellationToken) =>
        WriteBookingAsync(gymId, actorId, membershipRevision, classId, release: true, DecideRelease, cancellationToken);

    /// <summary>Validates the selected Student scope and class identifier before opening the write.</summary>
    private Task<ClassBookingWriteStatus> WriteBookingAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        bool release, Func<GymClassSession, bool, int, DateOnly?, DateOnly?, DateTimeOffset, ClassBookingWriteStatus> decide,
        CancellationToken cancellationToken)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || membershipRevision == Guid.Empty)
            return Task.FromResult(ClassBookingWriteStatus.Forbidden);
        if (classId == Guid.Empty) return Task.FromResult(ClassBookingWriteStatus.Invalid);
        return repository.WriteBookingAsync(gymId, actorId, membershipRevision, classId, release, decide,
            PaymentCoveragePolicy.BusinessDate, cancellationToken);
    }

    /// <summary>Checks the current Buenos Aires coverage date, class start and available capacity for a reservation.</summary>
    private static ClassBookingWriteStatus DecideReservation(GymClassSession session, bool hasBooking, int occupied,
        DateOnly? coverageStart, DateOnly? coverageEnd, DateTimeOffset now)
    {
        var today = PaymentCoveragePolicy.BusinessDate(now);
        if (coverageStart is not { } start || !PaymentCoveragePolicy.HasStarted(start, today) ||
            !PaymentCoveragePolicy.IsCurrent(PaymentCoveragePolicy.Status(coverageEnd, today)))
            return ClassBookingWriteStatus.CoverageRequired;
        if (session.IsCancelled || now >= session.StartsAt) return ClassBookingWriteStatus.Closed;
        return hasBooking || occupied < session.Capacity ? ClassBookingWriteStatus.Saved : ClassBookingWriteStatus.Full;
    }

    /// <summary>Checks that the caller still owns an active seat and the class has not yet started.</summary>
    private static ClassBookingWriteStatus DecideRelease(GymClassSession session, bool hasBooking, int occupied,
        DateOnly? coverageStart, DateOnly? coverageEnd, DateTimeOffset now) =>
        !hasBooking || session.IsCancelled ? ClassBookingWriteStatus.NotFound :
        now >= session.StartsAt ? ClassBookingWriteStatus.Closed : ClassBookingWriteStatus.Saved;
}
