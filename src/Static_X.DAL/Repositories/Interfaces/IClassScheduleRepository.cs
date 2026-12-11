using Entity;

namespace DAL.Repositories.Interfaces;

public interface IClassScheduleRepository
{
    Task<(IReadOnlyList<GymClassSession> Items, int TotalCount)?> ReadTrainerAgendaAsync(int gymId, string trainerId, Guid revision,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, int skip, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<ClassAttendanceReportProjection>> ReadAttendanceReportAsync(int gymId, string actorId, Guid revision,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, IReadOnlyList<ClassAttendanceProjection> Items)> ReadAttendanceAsync(
        int gymId, string actorId, Guid revision, Guid classId, int skip, int take, CancellationToken cancellationToken);

    Task<ClassScheduleWriteStatus> MarkAttendanceAsync(int gymId, string actorId, Guid revision, Guid classId,
        int studentId, bool present, CancellationToken cancellationToken);

    Task<ClassWaitlistDispatchBinding?> ReadWaitlistDispatchAsync(int gymId, CancellationToken cancellationToken);

    Task<Guid?> BeginWaitlistDispatchAsync(ClassWaitlistDispatchBinding binding, bool recipientMatches, CancellationToken cancellationToken,
        ClassWaitlistDispatchIdentity? sendingIdentity = null);
    Task<bool> RecordWaitlistDispatchStatusAsync(int gymId, Guid attemptId, ClassWaitlistDispatchIdentity sendingIdentity,
        string messageId, ClassWaitlistDispatchEvidence evidence, CancellationToken cancellationToken);

    Task<bool> CompleteWaitlistDispatchAsync(int gymId, Guid offerId, Guid attemptId,
        ClassWaitlistDispatchResult observation, CancellationToken cancellationToken);

    Task<ClassWaitlistNoticeClaim?> ClaimWaitlistNoticeAsync(int gymId, CancellationToken cancellationToken);

    Task<bool> RecheckWaitlistNoticeAsync(ClassWaitlistNoticeClaim claim, CancellationToken cancellationToken);

    Task<bool> CompleteWaitlistNoticeAsync(ClassWaitlistNoticeClaim claim, bool simulated, CancellationToken cancellationToken);

    Task<Guid?> ReadNextReconciliationClassAsync(int gymId, Guid? afterClassId, CancellationToken cancellationToken);

    Task<int> ReconcileWaitlistAsync(int gymId, Guid classId, Func<DateTimeOffset, DateOnly> businessDate,
        CancellationToken cancellationToken);

    Task<(ClassWaitlistOfferStatus Status, ClassWaitlistOfferProjection? Offer)> ReadWaitlistOfferAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<ClassWaitlistOfferStatus> WriteWaitlistOfferAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid offerId, bool decline, Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken);

    Task<(IReadOnlyList<GymClassSession> Items, int TotalCount)> ReadAgendaAsync(int gymId, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        int skip, int take, bool includeCancelled, CancellationToken cancellationToken);

    Task<(IReadOnlyList<StudentClassAgendaProjection> Items, int TotalCount)> ReadStudentAgendaAsync(int gymId,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, int skip, int take, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, ClassOccupancyProjection? Detail)> ReadOccupancyAsync(int gymId, AccountRole role,
        string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, IReadOnlyList<ClassEnrolleeProjection> Items)> ReadEnrolleesAsync(int gymId,
        string actorId, Guid membershipRevision, Guid classId, int skip, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClassBookingProjection>> ReadBookingsAsync(int gymId, string actorId, Guid membershipRevision,
        int skip, int take, CancellationToken cancellationToken);

    Task<ClassBookingWriteStatus> WriteBookingAsync(int gymId, string actorId, Guid membershipRevision, Guid classId, bool release,
        Func<GymClassSession, bool, int, DateOnly?, DateOnly?, DateTimeOffset, ClassBookingWriteStatus> decide,
        Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken);

    Task<(ClassWaitlistStatus Status, ClassWaitlistPositionProjection? Position)> ReadWaitlistPositionAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, IReadOnlyList<ClassWaitlistAdminEntryProjection> Items, Guid? NextEligibleEntryId)>
        ReadAdminWaitlistAsync(int gymId, string actorId, Guid membershipRevision, Guid classId, int skip, int take,
            Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken);

    Task<ClassWaitlistAssignmentStatus> AssignWaitlistAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid expectedEntryId, Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken);

    Task<ClassWaitlistStatus> WriteWaitlistAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        bool leave, Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken);

    Task<(ClassScheduleWriteStatus Status, GymClassSession? Session)> WriteAsync(int gymId, string actorId,
        Guid membershipRevision, Guid? id, Guid? expectedRevision, GymClassSession? changes, CancellationToken cancellationToken);
}
