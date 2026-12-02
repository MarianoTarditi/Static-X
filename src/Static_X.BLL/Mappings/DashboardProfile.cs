using AutoMapper;
using BLL.DTOs.Students;
using DAL.Repositories.Models;

namespace BLL.Mappings;

/// <summary>Maps persisted dashboard counts to the public student section.</summary>
public sealed class DashboardProfile : Profile
{
    /// <summary>Configures public count constructor parameters without changing their scope.</summary>
    public DashboardProfile()
    {
        CreateMap<DashboardStudentCounts, DashboardStudentsResponse>()
            .ForCtorParam("total", options => options.MapFrom(source => source.Total))
            .ForCtorParam("active", options => options.MapFrom(source => source.Active))
            .ForCtorParam("inactive", options => options.MapFrom(source => source.Inactive))
            .ForCtorParam("activeWithoutAccount", options => options.MapFrom(source => source.ActiveWithoutAccount));
    }
}
