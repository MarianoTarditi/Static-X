using AutoMapper;
using BLL.Services.Interfaces;
using BLL.DTOs.Students;
using BLL.Exceptions;
using DAL.Repositories.Exceptions;
using DAL.Repositories.Interfaces;
using Entity;
using System.ComponentModel.DataAnnotations;

namespace BLL;

// Validate student data and coordinate creation and queries within a gym.
/// <summary>Validates students and coordinates their creation, updates and queries within a gym.</summary>
public sealed partial class StudentService : IStudentService
{
    private readonly IStudentRepository repository;
    private readonly IMapper mapper;
    private readonly TimeProvider time;
    private readonly StudentDniLookup? dniLookup;
    private static readonly TimeZoneInfo RosterBusinessZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Receives student persistence, response mapping and the roster clock.</summary>
    public StudentService(IStudentRepository repository, IMapper mapper, TimeProvider? time = null, StudentDniLookup? dniLookup = null)
    {
        this.repository = repository;
        this.mapper = mapper;
        this.time = time ?? TimeProvider.System;
        this.dniLookup = dniLookup;
    }

    // Validate the gym and required fields, uppercase the email and request student persistence.
    /// <summary>Validates and normalizes student data and translates duplicate email conflicts into business errors.</summary>
    public async Task<StudentResponse> AddAsync(int gymId, CreateStudentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentNullException.ThrowIfNull(request);
        var normalizedEmail = NormalizeEmail(request.Email);
        var student = new Student
        {
            GymId = gymId,
            IsActive = true,
            FirstName = Required(request.Nombre, "nombre"),
            LastName = Required(request.Apellido, "apellido"),
            Email = normalizedEmail
        };
        // Every new ficha carries a gym-bound DNI lookup so reception can identify the person.
        student.DniLookup = (dniLookup ?? throw new StudentDniUnavailableException()).Require(gymId, request.Dni);
        try
        {
            return mapper.Map<StudentResponse>(await repository.AddAsync(student, cancellationToken));
        }
        catch (DuplicateStudentEmailException)
        {
            throw new StudentEmailConflictException();
        }
        catch (DuplicateStudentDniException)
        {
            throw new StudentDniConflictException();
        }
    }

    /// <summary>Validates and normalizes editable fields and updates the student within their gym.</summary>
    public async Task<StudentResponse?> UpdateAsync(int gymId, int studentId, UpdateStudentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        ArgumentNullException.ThrowIfNull(request);
        var normalizedEmail = NormalizeEmail(request.Email);
        var normalizedFirstName = Required(request.Nombre, "nombre");
        var normalizedLastName = Required(request.Apellido, "apellido");
        try
        {
            var student = await repository.UpdateAsync(gymId, studentId, normalizedFirstName, normalizedLastName, normalizedEmail, cancellationToken);
            return student is null ? null : mapper.Map<StudentResponse>(student);
        }
        catch (DuplicateStudentEmailException)
        {
            throw new StudentEmailConflictException();
        }
    }

    /// <summary>Normalizes email and enforces the same format and length for creation and updates.</summary>
    private static string NormalizeEmail(string email)
    {
        var normalizedEmail = Required(email, nameof(email)).ToUpperInvariant();
        if (normalizedEmail.Length > 320 || !new EmailAddressAttribute().IsValid(normalizedEmail))
            throw new ArgumentException("A valid email of at most 320 characters is required.", nameof(email));
        return normalizedEmail;
    }

    // Validate both identifiers before looking up the student within the specified gym.
    /// <summary>Validates identifiers and finds a student only within the requested gym.</summary>
    public async Task<StudentResponse?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        var student = await repository.FindAsync(gymId, studentId, cancellationToken, ResolveTrainerScope(trainerId, revision));
        return student is null ? null : mapper.Map<StudentResponse>(student);
    }

    /// <summary>Validates the staff scope and returns the exact ficha projection for one business date.</summary>
    public async Task<StudentProfileResponse?> FindProfileAsync(int gymId, AccountRole role, int studentId,
        CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer))
            throw new ArgumentException("The student profile requires a tenant staff role.", nameof(role));

        var now = time.GetUtcNow();
        var today = GetBusinessDate(now);
        var row = await repository.FindProfileRowAsync(gymId, studentId, now.UtcDateTime, today, today.AddDays(9), cancellationToken,
            ResolveTrainerScope(trainerId, revision, role == AccountRole.Trainer));
        return row is null ? null : new StudentProfileResponse(mapper.Map<StudentRosterRowResponse>(row.Student), today,
            row.TrainerAccountId, row.RegisteredOn);
    }

    /// <summary>Validates and normalizes filters and page bounds and maps persisted student records to public responses.</summary>
    public async Task<StudentListResponse> ListAsync(int gymId, StudentListRequest request, CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Page);
        if (request.PageSize < 1 || request.PageSize > 100)
            throw new ArgumentOutOfRangeException(nameof(request.PageSize));
        if (request.Search?.Length > 320)
            throw new ArgumentException("Search must contain at most 320 characters.", nameof(request.Search));
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (offset > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(request.Page), "The requested page offset is too large.");
        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim().ToUpperInvariant();
        var result = await repository.ListAsync(gymId, request.Activo, search, (int)offset, request.PageSize, cancellationToken, ResolveTrainerScope(trainerId, revision));
        return new StudentListResponse(mapper.Map<StudentResponse[]>(result.Items), request.Page, request.PageSize, result.TotalCount);
    }

    /// <summary>Validates trusted scope and roster criteria, then maps the filtered page for one business date.</summary>
    public async Task<StudentRosterResponse> ListRosterAsync(int gymId, AccountRole role, StudentRosterRequest request,
        CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer))
            throw new ArgumentException("The roster requires a tenant staff role.", nameof(role));
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Page);
        if (request.PageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(request.PageSize));
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (offset > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(request.Page));
        if (request.Search?.Length > 320)
            throw new ArgumentException("Search must contain at most 320 characters.", nameof(request.Search));
        if (request.PaymentStatus is PaymentStatus paymentStatus && !Enum.IsDefined(paymentStatus))
            throw new ArgumentOutOfRangeException(nameof(request.PaymentStatus));
        if (request.AppAccessState is StudentRosterAppAccessState appAccessState && !Enum.IsDefined(appAccessState))
            throw new ArgumentOutOfRangeException(nameof(request.AppAccessState));
        if (!Enum.IsDefined(request.Sort))
            throw new ArgumentOutOfRangeException(nameof(request.Sort));
        if (request.Trainer is not null && (string.IsNullOrWhiteSpace(request.Trainer) || request.Trainer.Length > 450))
            throw new ArgumentException("Trainer must be a nonblank account identifier.", nameof(request.Trainer));

        bool? hasRoutine = request.Routine switch
        {
            null => null,
            "any" => true,
            "none" => false,
            _ => throw new ArgumentException("Routine must be 'any' or 'none'.", nameof(request.Routine))
        };

        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();
        var now = time.GetUtcNow();
        var today = GetBusinessDate(now);
        // The last covered day is coverage end minus one. Up to seven days remaining means an end before today plus nine.
        var query = new StudentRosterQuery(request.Activo, search, request.PaymentStatus, request.AppAccessState,
            now.UtcDateTime, today, today.AddDays(9), (int)offset, request.PageSize, request.Sort, request.Descending)
        {
            RoutineReviewDue = role == AccountRole.Trainer && request.RoutineReviewDue,
            Registered = request.Registered,
            HasRoutine = hasRoutine,
            // The assigned-trainer filter is a GymAdmin view; a Trainer is always limited to its own coaching scope.
            AssignedTrainerId = role == AccountRole.GymAdmin ? request.Trainer : null,
            DniLookup = dniLookup is { IsConfigured: true } ? dniLookup.Compute(gymId, search) : null
        };
        var result = await repository.ListRosterAsync(gymId, query, cancellationToken, ResolveTrainerScope(trainerId, revision, role == AccountRole.Trainer));
        return new StudentRosterResponse(mapper.Map<StudentRosterRowResponse[]>(result.Items), request.Page, request.PageSize,
            result.TotalCount, today);
    }

    /// <summary>Requires the trusted trainer identity and revision whenever coaching scope is selected.</summary>
    private static TrainerStudentScope? ResolveTrainerScope(string? trainerId, Guid? revision, bool required = false)
    {
        if (!required && trainerId is null && revision is null) return null;
        if (string.IsNullOrWhiteSpace(trainerId) || trainerId.Length > 450 || revision is null || revision == Guid.Empty)
            throw new UnauthorizedAccessException();
        return new TrainerStudentScope(trainerId, revision.Value);
    }

    /// <summary>Converts the request instant to the Buenos Aires business date.</summary>
    private static DateOnly GetBusinessDate(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, RosterBusinessZone).DateTime);

    /// <summary>Deactivates the student record and suspends access for its explicitly linked Student account.</summary>
    public Task<StudentResponse?> DeactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default) =>
        SetActiveAsync(gymId, studentId, false, cancellationToken);

    /// <summary>Logically removes an unlinked ficha while retaining its audit history.</summary>
    public Task<bool?> DeleteUnlinkedAsync(int gymId, int studentId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        return repository.DeleteUnlinkedAsync(gymId, studentId, cancellationToken);
    }

    /// <summary>Reactivates the student record within the authorized gym.</summary>
    public Task<StudentResponse?> ReactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default) =>
        SetActiveAsync(gymId, studentId, true, cancellationToken);

    /// <summary>Unenrolls a registered student by suspending its same-gym access and deactivating its ficha.</summary>
    public async Task<StudentResponse?> UnenrollAsync(int gymId, int studentId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        var student = await repository.UnenrollAsync(gymId, studentId, cancellationToken);
        return student is null ? null : mapper.Map<StudentResponse>(student);
    }

    /// <summary>Validates identifiers and maps persisted state to a public response.</summary>
    private async Task<StudentResponse?> SetActiveAsync(int gymId, int studentId, bool active, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        var student = await repository.SetActiveAsync(gymId, studentId, active, cancellationToken);
        return student is null ? null : mapper.Map<StudentResponse>(student);
    }

    // Reject empty values with the affected field name; return text with surrounding whitespace removed.
    /// <summary>Rejects empty fields and trims surrounding whitespace.</summary>
    private static string Required(string? value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A value is required.", name) : value.Trim();
}
