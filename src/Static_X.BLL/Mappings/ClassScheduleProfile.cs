using AutoMapper;
using BLL.DTOs.Classes;
using Entity;

namespace BLL.Mappings;

/// <summary>Maps class schedule, booking and detail projections to their response contracts.</summary>
public sealed class ClassScheduleProfile : Profile
{
    /// <summary>Configures class response constructors from persisted values.</summary>
    public ClassScheduleProfile()
    {
        CreateMap<ClassWaitlistOfferProjection, ClassWaitlistOfferResponse>()
            .ForCtorParam("offerId", o => o.MapFrom(s => s.OfferId))
            .ForCtorParam("expiresAt", o => o.MapFrom(s => s.ExpiresAt));
        CreateMap<ClassOccupancyProjection, ClassOccupancyResponse>()
            .ForCtorParam("capacity", o => o.MapFrom(s => s.Capacity))
            .ForCtorParam("activeReservationCount", o => o.MapFrom(s => s.ActiveReservationCount))
            .ForCtorParam("availableSeats", o => o.MapFrom(s => Math.Max(0, s.Capacity - s.ActiveReservationCount - s.LiveOfferCount)))
            .ForCtorParam("isCancelled", o => o.MapFrom(s => s.IsCancelled));
        CreateMap<ClassEnrolleeProjection, ClassEnrolleeResponse>()
            .ForCtorParam("firstName", o => o.MapFrom(s => s.FirstName))
            .ForCtorParam("lastName", o => o.MapFrom(s => s.LastName));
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
        CreateMap<ClassWaitlistAdminEntryProjection, ClassWaitlistAdminEntryResponse>()
            .ForCtorParam("entryId", o => o.MapFrom(s => s.EntryId))
            .ForCtorParam("firstName", o => o.MapFrom(s => s.FirstName))
            .ForCtorParam("lastName", o => o.MapFrom(s => s.LastName));
        CreateMap<ClassWaitlistPositionProjection, ClassWaitlistPositionResponse>()
            .ForCtorParam("position", o => o.MapFrom(s => s.Position));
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
