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
            .ForCtorParam("appAccessState", options => options.MapFrom(source => source.AppAccessState));
    }
}
