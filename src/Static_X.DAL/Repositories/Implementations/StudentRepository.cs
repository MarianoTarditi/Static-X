using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using DAL.Repositories.Exceptions;
using Entity;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists students and queries their data within a gym.</summary>
public sealed partial class StudentRepository : IStudentRepository
{
    private readonly StaticXDbContext context;
    private readonly TimeProvider clock;
    private static readonly TimeZoneInfo BusinessZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Receives the context used to persist and query students.</summary>
    public StudentRepository(StaticXDbContext context, TimeProvider? clock = null)
    {
        this.context = context;
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>Adds the student to the context, saves changes and returns the persisted entity.</summary>
    public async Task<Student> AddAsync(Student student, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        student.IsActive = true;
        // DNI writers serialize on the gym mutex so the same-gym uniqueness check and insert are atomic.
        await using var transaction = context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(cancellationToken) : null;
        if (student.DniLookup is { } lookup && await TenantAccountLock.AcquireAsync(context, student.GymId, cancellationToken) == 1 &&
            await context.Alumnos.AnyAsync(s => s.GymId == student.GymId && s.DeletedAt == null && s.DniLookup == lookup, cancellationToken))
            throw new DuplicateStudentDniException();
        await context.Alumnos.AddAsync(student, cancellationToken);
        var movement = AddMovement(student, StudentMovementKind.Registration);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsStudentEmailDuplicate(exception))
        {
            context.Entry(movement).State = EntityState.Detached;
            context.Entry(student).State = EntityState.Detached;
            throw new DuplicateStudentEmailException();
        }
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return student;
    }

    /// <summary>Updates only record fields for a student located by gym and identifier.</summary>
    public async Task<Student?> UpdateAsync(int gymId, int studentId, string firstName, string lastName, string email,
        CancellationToken cancellationToken)
    {
        var student = await context.Alumnos.SingleOrDefaultAsync(
            s => s.GymId == gymId && s.Id == studentId && s.DeletedAt == null, cancellationToken);
        if (student is null) return null;

        student.FirstName = firstName;
        student.LastName = lastName;
        student.Email = email;
        // Issue a write even for identical fields so a deletion after retrieval is not reported as success.
        context.Entry(student).Property(s => s.FirstName).IsModified = true;
        context.Entry(student).Property(s => s.LastName).IsModified = true;
        context.Entry(student).Property(s => s.Email).IsModified = true;
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsStudentEmailDuplicate(exception))
        {
            context.Entry(student).State = EntityState.Detached;
            throw new DuplicateStudentEmailException();
        }
        return student;
    }

    /// <summary>Recognizes only the per-gym unique email index violation in supported providers.</summary>
    internal static bool IsStudentEmailDuplicate(DbUpdateException exception)
    {
        // Require both the provider error code and the exact affected index/columns;
        // unrelated unique, primary-key, foreign-key and connectivity errors must propagate.
        return exception.InnerException switch
        {
            SqlException sql => sql.Errors.Cast<SqlError>().Any(IsSqlStudentEmailDuplicate),
            SqliteException sqlite => sqlite.SqliteErrorCode == 19 && sqlite.SqliteExtendedErrorCode == 2067 &&
                sqlite.Message.Equals("SQLite Error 19: 'UNIQUE constraint failed: Alumnos.GimnasioId, Alumnos.Email'.", StringComparison.Ordinal),
            _ => false
        };
    }

    /// <summary>Checks the SQL Server code and the first quoted identifiers of the affected object and index.</summary>
    private static bool IsSqlStudentEmailDuplicate(SqlError error)
    {
        // SQL Server localizes the surrounding text, but quotes the object and index
        // before the duplicate value. Never match identifiers inside that value.
        var quoted = error.Message.Split('\'');
        return error.Number == 2601 && quoted.Length >= 5 &&
            quoted[1] == "dbo.Alumnos" && quoted[3] == "IX_Alumnos_GimnasioId_Email";
    }

    /// <summary>Finds an untracked student by identifier and owning gym.</summary>
    public Task<Student?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken, TrainerStudentScope? trainer = null) =>
        TrainerCoachingScope.Apply(context, context.Alumnos.AsNoTracking(), gymId, trainer)
            .SingleOrDefaultAsync(s => s.Id == studentId && s.DeletedAt == null, cancellationToken);

    /// <summary>Reads one authorized ficha and its summary details in a single query.</summary>
    public Task<StudentProfileRow?> FindProfileRowAsync(int gymId, int studentId, DateTime utcNow, DateOnly businessDate,
        DateOnly expiringBefore, CancellationToken cancellationToken, TrainerStudentScope? trainer = null) =>
        StudentRosterQueries.ExactProfile(context, gymId, studentId, utcNow, businessDate, expiringBefore, trainer)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Counts gym matches and retrieves an ordered untracked page using sequential queries.</summary>
    public async Task<StudentPage> ListAsync(int gymId, bool? active, string? search, int offset, int pageSize, CancellationToken cancellationToken, TrainerStudentScope? trainer = null)
    {
        var query = TrainerCoachingScope.Apply(context, context.Alumnos, gymId, trainer).Where(s => s.DeletedAt == null);
        if (active.HasValue) query = query.Where(s => s.IsActive == active.Value);
        if (search is not null)
            query = query.Where(s => s.FirstName.ToUpper().Contains(search) ||
                s.LastName.ToUpper().Contains(search) || s.Email.ToUpper().Contains(search));
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.AsNoTracking().OrderBy(s => s.Id).Skip(offset).Take(pageSize).ToListAsync(cancellationToken);
        return new StudentPage(items, totalCount);
    }

    /// <summary>Counts the roster matches and reads the bounded page using the same SQL criteria.</summary>
    public async Task<StudentRosterPage> ListRosterAsync(int gymId, StudentRosterQuery query, CancellationToken cancellationToken, TrainerStudentScope? trainer = null)
    {
        var filtered = StudentRosterQueries.Filtered(context, gymId, query, trainer).TagWith("StudentRoster");
        var count = await filtered.CountAsync(cancellationToken);
        var items = await StudentRosterQueries.Page(filtered, query.Offset, query.PageSize, query.Sort, query.Descending).ToListAsync(cancellationToken);
        return new StudentRosterPage(items, count);
    }

    /// <summary>Synchronizes the student record and explicit Student membership suspension without changing person credentials.</summary>
    public async Task<Student?> SetActiveAsync(int gymId, int studentId, bool active, CancellationToken cancellationToken)
    {
        var student = await context.Alumnos.SingleOrDefaultAsync(
            s => s.GymId == gymId && s.Id == studentId && s.DeletedAt == null, cancellationToken);
        if (student is null) return null;
        // Preserve the historical unlinked save/refresh and post-save cancellation contract.
        // AccountId is a concurrency token: an invitation that binds after this read makes this write fail closed.
        if (student.AccountId is null)
            return await SaveStateAsync(student, active, false, cancellationToken);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        await context.Entry(student).ReloadAsync(cancellationToken);
        if (context.Entry(student).State == EntityState.Detached || student.GymId != gymId)
            throw new DbUpdateConcurrencyException("The student is no longer available in the requested gym.");
        var accessChanged = false;
        if (student.AccountId is not null)
        {
            var registered = await IsRegisteredAsync(gymId, student.AccountId, cancellationToken);
            // Once registered, the ficha can no longer be deactivated: only the student can be unenrolled.
            if (!active && registered) throw new StudentRegistrationStateException(true);
            var membership = await ReadStudentMembershipAsync(gymId, student.AccountId, cancellationToken);
            if (membership.StudentAccessSuspended != !active)
            {
                membership.IsEnabled = active && membership.IsAccepted && !membership.IsBlocked;
                membership.StudentAccessSuspended = !active;
                membership.Revision = Guid.NewGuid();
                accessChanged = registered;
            }
        }
        var persisted = await SaveStateAsync(student, active, accessChanged, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return persisted;
    }

    /// <summary>Logically deletes only an account-free ficha under the gym lock, preserving its row, payments and movements.</summary>
    public async Task<bool?> DeleteUnlinkedAsync(int gymId, int studentId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        var student = await context.Alumnos.SingleOrDefaultAsync(s => s.GymId == gymId && s.Id == studentId && s.DeletedAt == null, cancellationToken);
        if (student is null) return null;
        if (student.AccountId is not null) return false;
        // A deleted ficha is permanently inactive, so every write path that requires an active ficha rejects it.
        if (student.IsActive) AddMovement(student, StudentMovementKind.Deactivation);
        student.IsActive = false;
        student.DeletedAt = clock.GetUtcNow().ToUniversalTime();
        // Release the gym-unique DNI lookup so a corrected ficha can reuse it; the email index already ignores deleted rows.
        student.DniLookup = null;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Suspends a registered student's same-gym access and deactivates its ficha atomically, keeping its history.</summary>
    public async Task<Student?> UnenrollAsync(int gymId, int studentId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        var student = await context.Alumnos.SingleOrDefaultAsync(s => s.GymId == gymId && s.Id == studentId && s.DeletedAt == null, cancellationToken);
        if (student is null) return null;
        if (student.AccountId is null || !await IsRegisteredAsync(gymId, student.AccountId, cancellationToken))
            throw new StudentRegistrationStateException(false);
        var membership = await ReadStudentMembershipAsync(gymId, student.AccountId, cancellationToken);
        // A no-op repeat preserves the membership revision and records no movement.
        if (!membership.StudentAccessSuspended || student.IsActive)
        {
            if (!membership.StudentAccessSuspended)
            {
                membership.IsEnabled = false;
                membership.StudentAccessSuspended = true;
                membership.Revision = Guid.NewGuid();
            }
            // The ficha follows the student: unenrollment also deactivates it in the same transaction.
            student.IsActive = false;
            AddMovement(student, StudentMovementKind.Deactivation);
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return await FindAsync(gymId, studentId, cancellationToken);
    }

    /// <summary>Applies the roster registration predicate: an accepted Student membership or a consumed Student invitation.</summary>
    private async Task<bool> IsRegisteredAsync(int gymId, string accountId, CancellationToken cancellationToken) =>
        await context.GymMemberships.AnyAsync(m => m.GymId == gymId && m.AccountId == accountId &&
            m.Role == AccountRole.Student && m.IsAccepted, cancellationToken) ||
        await context.ActivationInvitations.AnyAsync(i => i.GymId == gymId && i.AccountId == accountId &&
            i.ExpectedRole == AccountRole.Student && i.ConsumedAt != null, cancellationToken);

    /// <summary>Reads the explicit consistent same-gym Student membership for a linked ficha.</summary>
    private async Task<GymMembership> ReadStudentMembershipAsync(int gymId, string accountId, CancellationToken cancellationToken)
    {
        var membership = await context.GymMemberships.SingleOrDefaultAsync(m => m.AccountId == accountId &&
            m.GymId == gymId && m.Role == AccountRole.Student, cancellationToken);
        if (membership is null || membership.IsEnabled != (membership.IsAccepted && !membership.IsBlocked && !membership.StudentAccessSuspended))
            throw new InvalidOperationException("The explicit student membership is missing or inconsistent.");
        return membership;
    }

    /// <summary>Saves only record state and refreshes its data while checking the original link against concurrent changes.</summary>
    private async Task<Student> SaveStateAsync(Student student, bool active, bool accessChanged, CancellationToken cancellationToken)
    {
        var changed = context.Entry(student).Property(s => s.IsActive).OriginalValue != active || accessChanged;
        var movement = changed ? AddMovement(student, active ? StudentMovementKind.Reactivation : StudentMovementKind.Deactivation) : null;
        student.IsActive = active;
        // Force an UPDATE even for an idempotent call so a concurrent deletion cannot produce false success.
        context.Entry(student).Property(s => s.IsActive).IsModified = true;
        try { await context.SaveChangesAsync(cancellationToken); }
        catch
        {
            if (movement is not null) context.Entry(movement).State = EntityState.Detached;
            throw;
        }
        return await FindAsync(student.GymId, student.Id, cancellationToken)
            ?? throw new DbUpdateConcurrencyException("The student is no longer available in the requested gym after the state update.");
    }

    /// <summary>Stages a dated movement in the same save as its ficha change.</summary>
    private StudentMovement AddMovement(Student student, StudentMovementKind kind)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        var movement = new StudentMovement { Student = student, GymId = student.GymId, Kind = kind, OccurredAt = now,
            BusinessDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, BusinessZone).DateTime) };
        context.Set<StudentMovement>().Add(movement);
        return movement;
    }
}
