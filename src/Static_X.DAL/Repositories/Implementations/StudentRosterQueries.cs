using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Composes the tenant-scoped read model using only scalar and existence subqueries.</summary>
internal static class StudentRosterQueries
{
    /// <summary>Filters fichas by permanent registration: an accepted Student membership or a consumed Student invitation for the linked account.</summary>
    internal static IQueryable<Student> WhereRegistered(StaticXDbContext context, IQueryable<Student> students, int gymId, bool registered) =>
        students.Where(s => (s.AccountId != null && (context.GymMemberships.Any(m => m.GymId == gymId &&
                m.AccountId == s.AccountId && m.Role == AccountRole.Student && m.IsAccepted) ||
            context.ActivationInvitations.Any(i => i.GymId == gymId && i.AccountId == s.AccountId &&
                i.ExpectedRole == AccountRole.Student && i.ConsumedAt != null))) == registered);

    /// <summary>Applies all roster filters to the source shared by the count and page.</summary>
    internal static IQueryable<StudentRosterRow> Filtered(StaticXDbContext context, int gymId, StudentRosterQuery criteria, TrainerStudentScope? trainer = null)
    {
        var students = TrainerCoachingScope.Apply(context, context.Alumnos.AsNoTracking().Where(s => s.DeletedAt == null), gymId, trainer);
        if (criteria.RoutineReviewDue)
            students = students.Where(student => context.StudentRoutines.Any(routine => routine.StudentId == student.Id &&
                routine.ReviewOn != null && routine.ReviewOn <= criteria.BusinessDate));
        if (criteria.HasRoutine is bool hasRoutine)
            students = students.Where(student => context.StudentRoutines.Any(routine => routine.StudentId == student.Id) == hasRoutine);
        if (criteria.Active is bool active)
            students = students.Where(s => s.IsActive == active);
        if (criteria.AssignedTrainerId is string assignedTrainerId)
            students = students.Where(s => context.Set<StudentTrainerAssignment>().Any(a => a.GymId == gymId && a.StudentId == s.Id &&
                a.TrainerAccountId == assignedTrainerId));
        if (criteria.Registered is bool registered)
            students = WhereRegistered(context, students, gymId, registered);
        if (criteria.Name is string name)
        {
            // Fold both operands in SQL so provider-specific casing cannot disagree with .NET casing.
            var dniLookup = criteria.DniLookup;
            // An exact gym-bound DNI lookup value, when supplied, widens the text match without exposing the stored DNI.
            students = students.Where(s => (s.FirstName + " " + s.LastName).ToUpper().Contains(EF.Parameter(name).ToUpper()) ||
                (dniLookup != null && s.DniLookup == dniLookup));
        }

        var rows = Project(context, gymId, students, criteria.UtcNow, criteria.BusinessDate, criteria.ExpiringBefore, trainer is not null);
        if (criteria.PaymentStatus is PaymentStatus paymentStatus)
            rows = rows.Where(row => row.PaymentStatus == paymentStatus);
        if (criteria.AppAccessState is StudentRosterAppAccessState appAccessState)
            rows = rows.Where(row => row.AppAccessState == appAccessState);
        return rows;
    }

    /// <summary>Scopes the exact ficha by both tenant and identifier before projecting its roster fields.</summary>
    internal static IQueryable<StudentProfileRow> ExactProfile(StaticXDbContext context, int gymId, int studentId,
        DateTime now, DateOnly today, DateOnly expiringBefore, TrainerStudentScope? trainer)
    {
        var students = TrainerCoachingScope.Apply(context, context.Alumnos.AsNoTracking(), gymId, trainer)
            .Where(row => row.Id == studentId && row.DeletedAt == null);
        var roster = Project(context, gymId, students, now, today, expiringBefore, trainer is not null);
        return from student in roster
               select new StudentProfileRow(student,
                   context.Set<StudentTrainerAssignment>().Where(row => row.GymId == gymId && row.StudentId == student.Id)
                       .Select(row => row.TrainerAccountId).FirstOrDefault(),
                   context.Set<StudentMovement>().Where(row => row.GymId == gymId && row.StudentId == student.Id && row.Kind == StudentMovementKind.Registration)
                       .OrderBy(row => row.BusinessDate).Select(row => (DateOnly?)row.BusinessDate).FirstOrDefault());
    }

    /// <summary>Projects ficha, coverage, admission and access-state dates for the supplied tenant-scoped students.</summary>
    private static IQueryable<StudentRosterRow> Project(StaticXDbContext context, int gymId, IQueryable<Student> students,
        DateTime now, DateOnly today, DateOnly expiringBefore, bool hidePaymentDetails)
    {
        // Issuance history supplies the order only; sent, lease, token and retry state are irrelevant to admission.
        var issued = from invitation in context.ActivationInvitations
                     join issuance in context.ActivationOutbox on invitation.Id equals issuance.InvitationId
                     where invitation.GymId == gymId && invitation.ExpectedRole == AccountRole.Student
                     select new { Invitation = invitation, IssuanceId = issuance.Id, issuance.CreatedAt };
        var payments = context.Payments.Where(p => p.GymId == gymId && p.VoidedAt == null).OrderByDescending(p => p.Sequence);
        return from s in students
                let end = payments.Where(p => p.StudentId == s.Id).Select(p => (DateOnly?)p.CoverageEndExclusive).FirstOrDefault()
                // Registration is permanent history: an accepted Student membership or a consumed Student invitation.
                let registered = s.AccountId != null && (context.GymMemberships.Any(m => m.GymId == gymId && m.AccountId == s.AccountId &&
                        m.Role == AccountRole.Student && m.IsAccepted) || context.ActivationInvitations.Any(i => i.GymId == gymId &&
                        i.AccountId == s.AccountId && i.ExpectedRole == AccountRole.Student && i.ConsumedAt != null))
                let trainerId = context.Set<StudentTrainerAssignment>().Where(row => row.GymId == gymId && row.StudentId == s.Id)
                    .Select(row => row.TrainerAccountId).FirstOrDefault()
                let trainer = context.Users.Where(u => u.Id == trainerId).Select(u => new { u.FirstName, u.LastName, u.Email }).FirstOrDefault()
                let liveFicha = s.IsActive && context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled)
                let admitted = liveFicha && s.AccountId != null && context.GymMemberships.Any(m =>
                    m.GymId == gymId && m.AccountId == s.AccountId && m.Role == AccountRole.Student &&
                    m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended &&
                    context.Users.Any(u => u.Id == m.AccountId && u.IsEnabled && u.EmailConfirmed))
                let pending = liveFicha && (from request in context.TenantInvitationRequests
                                            join u in context.Users on request.AccountId equals u.Id
                                            where request.GymId == gymId && request.StudentId == s.Id && request.Role == AccountRole.Student &&
                                                request.NormalizedEmail == u.NormalizedEmail && u.IsEnabled &&
                                                context.GymMemberships.Any(m => m.GymId == gymId && m.AccountId == u.Id &&
                                                    m.Role == AccountRole.Student && !m.IsAccepted && !m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended)
                                            select u).Any(u => issued.Any(current => current.Invitation.AccountId == u.Id &&
                    // Pick the latest issuance first, including terminal entries that supersede older invitations.
                    current.IssuanceId == issued.Where(entry => entry.Invitation.AccountId == u.Id)
                        .OrderByDescending(entry => entry.CreatedAt).ThenByDescending(entry => entry.IssuanceId)
                        .Select(entry => entry.IssuanceId).FirstOrDefault() &&
                    current.Invitation.ConsumedAt == null && current.Invitation.RevokedAt == null && current.Invitation.ExpiresAt > now &&
                    (current.Invitation.RequiresOwnershipAcceptance
                        ? s.AccountId == null && u.EmailConfirmed && u.PasswordHash != null
                        : s.AccountId == u.Id && !u.EmailConfirmed && u.PasswordHash == null)))
                select new StudentRosterRow
                {
                    Id = s.Id,
                    FirstName = s.FirstName,
                    LastName = s.LastName,
                    Email = s.Email,
                    IsActive = s.IsActive,
                     CoverageEndExclusive = hidePaymentDetails ? null : end,
                     LastPaidOn = hidePaymentDetails ? null : payments.Where(p => p.StudentId == s.Id).Select(p => (DateOnly?)p.PaidOn).FirstOrDefault(),
                     LastPaymentMethod = hidePaymentDetails ? null : payments.Where(p => p.StudentId == s.Id).Select(p => (PaymentMethod?)p.Method).FirstOrDefault(),
                    PaymentStatus = end == null ? PaymentStatus.NoPayments : end <= today ? PaymentStatus.Expired :
                        end < expiringBefore ? PaymentStatus.ExpiringSoon : PaymentStatus.Current,
                    AppAccessState = admitted ? StudentRosterAppAccessState.Active : pending ? StudentRosterAppAccessState.PendingInvitation :
                        s.AccountId == null ? StudentRosterAppAccessState.NoAccount :
                        // A registered student is never an inactive ficha: a legacy inactive ficha reads as unenrolled.
                        !s.IsActive && !registered ? StudentRosterAppAccessState.InactiveFicha :
                        !s.IsActive ? StudentRosterAppAccessState.AccessSuspended :
                        // A disabled person, or a blocked, suspended or disabled accepted same-gym Student membership.
                        context.Users.Any(u => u.Id == s.AccountId && !u.IsEnabled) || context.GymMemberships.Any(m =>
                            m.GymId == gymId && m.AccountId == s.AccountId && m.Role == AccountRole.Student &&
                            (m.IsBlocked || m.StudentAccessSuspended || (m.IsAccepted && !m.IsEnabled)))
                            ? StudentRosterAppAccessState.AccessSuspended
                            // Never admitted: expired, revoked or superseded invitation, unconfirmed email or stale link.
                            : StudentRosterAppAccessState.InvitationExpired,
                    // Restorable only when the gym-owned suspension is the sole cause: enabled person, accepted unblocked membership.
                    AccessRestorable = !admitted && !pending && s.AccountId != null && (s.IsActive || registered) &&
                        context.Users.Any(u => u.Id == s.AccountId && u.IsEnabled) && context.GymMemberships.Any(m =>
                            m.GymId == gymId && m.AccountId == s.AccountId && m.Role == AccountRole.Student &&
                            m.StudentAccessSuspended && m.IsAccepted && !m.IsBlocked && !m.IsEnabled),
                    Registered = registered,
                    AccountLinked = s.AccountId != null,
                    // Display dates for the access state, read from persisted invitation, outbox and registration history.
                    AccessActivatedAt = s.AccountId == null ? null : context.ActivationInvitations
                        .Where(i => i.GymId == gymId && i.AccountId == s.AccountId && i.ExpectedRole == AccountRole.Student && i.ConsumedAt != null)
                        .Max(i => i.ConsumedAt),
                    LastInvitedAt = issued.Where(entry => context.TenantInvitationRequests.Any(request => request.GymId == gymId &&
                            request.StudentId == s.Id && request.Role == AccountRole.Student && request.AccountId == entry.Invitation.AccountId))
                        .Max(entry => (DateTime?)entry.CreatedAt),
                    RegisteredOn = context.Set<StudentMovement>()
                        .Where(row => row.GymId == gymId && row.StudentId == s.Id && row.Kind == StudentMovementKind.Registration)
                        .Min(row => (DateOnly?)row.BusinessDate),
                    TrainerAccountId = trainerId,
                    // Only the display name/email already visible to staff; never credentials or membership state.
                    TrainerFirstName = trainer == null ? null : trainer.FirstName,
                    TrainerLastName = trainer == null ? null : trainer.LastName,
                    TrainerEmail = trainer == null ? null : trainer.Email,
                    HasRoutine = context.StudentRoutines.Any(routine => routine.StudentId == s.Id),
                    HasDni = s.DniLookup != null
                };
    }

    /// <summary>Orders the requested roster field with stable ID ties before paging.</summary>
    internal static IQueryable<StudentRosterRow> Page(IQueryable<StudentRosterRow> rows, int offset, int pageSize,
        StudentRosterSort? sort = null, bool descending = false)
    {
        sort ??= StudentRosterSort.CoverageEnd;
        var ordered = sort switch
        {
            var item when item == StudentRosterSort.Student => descending
                ? rows.OrderByDescending(row => row.FirstName).ThenByDescending(row => row.LastName).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.FirstName).ThenBy(row => row.LastName).ThenBy(row => row.Id),
            var item when item == StudentRosterSort.LastPayment => descending
                ? rows.OrderBy(row => row.LastPaidOn == null).ThenByDescending(row => row.LastPaidOn).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.LastPaidOn == null).ThenBy(row => row.LastPaidOn).ThenBy(row => row.Id),
            _ => descending
                ? rows.OrderBy(row => row.CoverageEndExclusive == null).ThenByDescending(row => row.CoverageEndExclusive).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.CoverageEndExclusive == null).ThenBy(row => row.CoverageEndExclusive).ThenBy(row => row.Id)
        };
        return ordered.Skip(offset).Take(pageSize);
    }
}
