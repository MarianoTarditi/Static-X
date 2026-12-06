using AutoMapper;
using BLL.DTOs.Classes;
using Entity;

namespace BLL.Mappings;

/// <summary>Maps persisted class occurrences without exposing tenant data.</summary>
public sealed class ClassScheduleProfile : Profile
{
    /// <summary>Configures agenda and booking response constructors from persisted values.</summary>
    public ClassScheduleProfile()
    {
        CreateMap<GymClassSession, ClassScheduleResponse>()
            .ForCtorParam("id", o => o.MapFrom(s => s.Id))
            .ForCtorParam("name", o => o.MapFrom(s => s.Name))
            .ForCtorParam("trainerAccountId", o => o.MapFrom(s => s.TrainerAccountId))
            .ForCtorParam("startsAt", o => o.MapFrom(s => s.StartsAt))
            .ForCtorParam("endsAt", o => o.MapFrom(s => s.EndsAt))
            .ForCtorParam("capacity", o => o.MapFrom(s => s.Capacity))
            .ForCtorParam("room", o => o.MapFrom(s => s.Room))
            .ForCtorParam("isCancelled", o => o.MapFrom(s => s.IsCancelled))
            .ForCtorParam("revision", o => o.MapFrom(s => s.Revision));
        CreateMap<ClassBookingProjection, ClassBookingItemResponse>()
            .ForCtorParam("classId", o => o.MapFrom(s => s.ClassId))
            .ForCtorParam("name", o => o.MapFrom(s => s.Name))
            .ForCtorParam("startsAt", o => o.MapFrom(s => s.StartsAt))
            .ForCtorParam("endsAt", o => o.MapFrom(s => s.EndsAt))
            .ForCtorParam("room", o => o.MapFrom(s => s.Room));
        CreateMap<StudentClassAgendaProjection, StudentClassAgendaItemResponse>()
            .ForCtorParam("id", o => o.MapFrom(s => s.Id))
            .ForCtorParam("name", o => o.MapFrom(s => s.Name))
            .ForCtorParam("startsAt", o => o.MapFrom(s => s.StartsAt))
            .ForCtorParam("endsAt", o => o.MapFrom(s => s.EndsAt))
            .ForCtorParam("capacity", o => o.MapFrom(s => s.Capacity))
            .ForCtorParam("room", o => o.MapFrom(s => s.Room))
            .ForCtorParam("availableSeats", o => o.MapFrom(s => s.AvailableSeats));
    }
}
