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
        CreateMap<Student, StudentResponse>()
            .ForCtorParam("id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("nombre", options => options.MapFrom(source => source.FirstName))
            .ForCtorParam("apellido", options => options.MapFrom(source => source.LastName))
            .ForCtorParam("email", options => options.MapFrom(source => source.Email))
            .ForCtorParam("activo", options => options.MapFrom(source => source.IsActive));
    }
}
