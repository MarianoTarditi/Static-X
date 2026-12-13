using BLL.DTOs.Classes;
using Entity;

namespace BLL.Services.Interfaces;

public interface IClassScheduleService
{
    Task<ClassAttendanceReportResponse> ReadAttendanceReportAsync(int gymId, string actorId, Guid revision,
        ClassAttendanceReportRequest request, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, ClassAttendancePageResponse? Detail)> ReadAttendanceAsync(int gymId, AccountRole role,
        string actorId, Guid revision, Guid classId, ClassEnrolleePageRequest request, CancellationToken cancellationToken);

    Task<ClassScheduleWriteStatus> MarkAttendanceAsync(int gymId, AccountRole role, string actorId, Guid revision,
        Guid classId, int studentId, ClassAttendanceRequest request, CancellationToken cancellationToken);

    Task<(ClassWaitlistOfferStatus Status, ClassWaitlistOfferResponse? Offer)> ReadWaitlistOfferAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<ClassWaitlistOfferStatus> ConfirmWaitlistOfferAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid offerId, CancellationToken cancellationToken);

    Task<ClassWaitlistOfferStatus> DeclineWaitlistOfferAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid offerId, CancellationToken cancellationToken);

    Task<ClassAgendaResponse> ReadForStaffAsync(int gymId, ClassAgendaRequest request, CancellationToken cancellationToken);
    Task<ClassAgendaResponse?> ReadForTrainerAsync(int gymId, string trainerId, Guid revision, ClassAgendaRequest request, CancellationToken cancellationToken);

    Task<StudentClassAgendaResponse> ReadForStudentAsync(int gymId, ClassAgendaRequest request, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, ClassOccupancyResponse? Detail)> ReadOccupancyAsync(int gymId, AccountRole role,
        string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, ClassEnrolleePageResponse? Detail)> ReadEnrolleesAsync(int gymId, AccountRole role,
        string actorId, Guid membershipRevision, Guid classId, ClassEnrolleePageRequest request, CancellationToken cancellationToken);

    Task<ClassBookingListResponse?> ReadBookingsAsync(int gymId, string actorId, Guid membershipRevision,
        ClassBookingListRequest request, CancellationToken cancellationToken);

    Task<(ClassWaitlistStatus Status, ClassWaitlistPositionResponse? Position)> ReadWaitlistPositionAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<(ClassDetailReadStatus Status, ClassWaitlistAdminPageResponse? Page)> ReadAdminWaitlistAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, ClassWaitlistAdminPageRequest request,
        CancellationToken cancellationToken);

    Task<ClassWaitlistAssignmentStatus> AssignWaitlistAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, ClassWaitlistAssignmentRequest request, CancellationToken cancellationToken);

    Task<ClassWaitlistStatus> JoinWaitlistAsync(int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<ClassWaitlistStatus> LeaveWaitlistAsync(int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<ClassBookingWriteStatus> ReserveAsync(int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<ClassBookingWriteStatus> ReleaseAsync(int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken);

    Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)> ScheduleAsync(int gymId, string actorId,
        Guid membershipRevision, ClassScheduleRequest request, CancellationToken cancellationToken);

    Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)> RescheduleAsync(int gymId, string actorId,
        Guid membershipRevision, Guid id, Guid expectedRevision, ClassScheduleRequest request, CancellationToken cancellationToken);

    Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)> CancelAsync(int gymId, string actorId,
        Guid membershipRevision, Guid id, Guid expectedRevision, CancellationToken cancellationToken);
}
