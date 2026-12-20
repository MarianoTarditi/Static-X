using AutoMapper;
using BLL.DTOs.Students;
using Entity;

namespace BLL.Mappings;

/// <summary>Defines mappings from persisted students to public records.</summary>
public sealed class StudentProfile : Profile
{
    /// <summary>Configures response constructor parameters without modifying or validating the entity.</summary>
    public StudentProfile()
    {
        CreateMap<StudentTrainerAssignment, StudentTrainerResponse>()
            .ForCtorParam("studentId", options => options.MapFrom(row => row.StudentId))
            .ForCtorParam("trainerAccountId", options => options.MapFrom(row => row.TrainerAccountId));
        CreateMap<Student, StudentResponse>()
            .ForCtorParam("id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("nombre", options => options.MapFrom(source => source.FirstName))
            .ForCtorParam("apellido", options => options.MapFrom(source => source.LastName))
            .ForCtorParam("email", options => options.MapFrom(source => source.Email))
            .ForCtorParam("activo", options => options.MapFrom(source => source.IsActive));

        CreateMap<StudentRosterRow, StudentRosterRowResponse>()
            .ForCtorParam("id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("nombre", options => options.MapFrom(source => source.FirstName))
            .ForCtorParam("apellido", options => options.MapFrom(source => source.LastName))
            .ForCtorParam("email", options => options.MapFrom(source => source.Email))
            .ForCtorParam("activo", options => options.MapFrom(source => source.IsActive))
            .ForCtorParam("paymentStatus", options => options.MapFrom(source => source.PaymentStatus))
            .ForCtorParam("paidThrough", options => options.MapFrom(source => source.CoverageEndExclusive.HasValue
                ? source.CoverageEndExclusive.Value.AddDays(-1) : (DateOnly?)null))
            .ForCtorParam("lastPaidOn", options => options.MapFrom(source => source.LastPaidOn))
            .ForCtorParam("lastPaymentMethod", options => options.MapFrom(source => source.LastPaymentMethod))
            .ForCtorParam("appAccessState", options => options.MapFrom(source => source.AppAccessState))
            .ForCtorParam("accessActivatedAt", options => options.MapFrom(source => Utc(source.AccessActivatedAt)))
            .ForCtorParam("lastInvitedAt", options => options.MapFrom(source => Utc(source.LastInvitedAt)))
            .ForCtorParam("registeredOn", options => options.MapFrom(source => source.RegisteredOn))
            .ForCtorParam("accessRestorable", options => options.MapFrom(source => source.AccessRestorable))
            .ForCtorParam("registered", options => options.MapFrom(source => source.Registered))
            .ForCtorParam("trainerAccountId", options => options.MapFrom(source => source.TrainerAccountId))
            .ForCtorParam("accountLinked", options => options.MapFrom(source => source.AccountLinked))
            .ForCtorParam("trainerName", options => options.MapFrom(source => TrainerDisplayName(source)))
            .ForCtorParam("hasRoutine", options => options.MapFrom(source => source.HasRoutine))
            .ForCtorParam("hasDni", options => options.MapFrom(source => source.HasDni));
    }

    /// <summary>Marks a persisted UTC timestamp as UTC without shifting it.</summary>
    private static DateTimeOffset? Utc(DateTime? value) =>
        value is DateTime utc ? new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)) : null;

    /// <summary>Composes the assigned trainer's display name, falling back to email when the person has no name.</summary>
    private static string? TrainerDisplayName(StudentRosterRow row)
    {
        if (row.TrainerAccountId is null) return null;
        var name = $"{row.TrainerFirstName} {row.TrainerLastName}".Trim();
        return name.Length > 0 ? name : row.TrainerEmail;
    }
}
