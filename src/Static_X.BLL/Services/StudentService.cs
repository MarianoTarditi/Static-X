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
public sealed class StudentService : IStudentService
{
    private readonly IStudentRepository repository;
    private readonly IMapper mapper;

    /// <summary>Receives the student repository and public response mapper.</summary>
    public StudentService(IStudentRepository repository, IMapper mapper)
    {
        this.repository = repository;
        this.mapper = mapper;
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
        try
        {
            return mapper.Map<StudentResponse>(await repository.AddAsync(student, cancellationToken));
        }
        catch (DuplicateStudentEmailException)
        {
            throw new StudentEmailConflictException();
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
    public async Task<StudentResponse?> FindAsync(int gymId, int studentId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(studentId);
        var student = await repository.FindAsync(gymId, studentId, cancellationToken);
        return student is null ? null : mapper.Map<StudentResponse>(student);
    }

    /// <summary>Validates and normalizes filters and page bounds and maps persisted student records to public responses.</summary>
    public async Task<StudentListResponse> ListAsync(int gymId, StudentListRequest request, CancellationToken cancellationToken = default)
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
        var result = await repository.ListAsync(gymId, request.Activo, search, (int)offset, request.PageSize, cancellationToken);
        return new StudentListResponse(mapper.Map<StudentResponse[]>(result.Items), request.Page, request.PageSize, result.TotalCount);
    }

    /// <summary>Deactivates the student record and suspends access for its explicitly linked Student account.</summary>
    public Task<StudentResponse?> DeactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default) =>
        SetActiveAsync(gymId, studentId, false, cancellationToken);

    /// <summary>Reactivates the student record within the authorized gym.</summary>
    public Task<StudentResponse?> ReactivateAsync(int gymId, int studentId, CancellationToken cancellationToken = default) =>
        SetActiveAsync(gymId, studentId, true, cancellationToken);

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
