using AutoMapper;
using BLL.DTOs.Students;
using Entity;

namespace BLL.Mappings;

/// <summary>Defines mappings from published content to routine responses.</summary>
public sealed class RoutineProfile : Profile
{
    /// <summary>Configures constructor parameters and day and exercise ordering.</summary>
    public RoutineProfile()
    {
        CreateMap<StudentRoutine, RoutineResponse>()
            .ForCtorParam("revision", value => value.MapFrom(r => r.Revision))
            .ForCtorParam("title", value => value.MapFrom(r => r.Title))
            .ForCtorParam("instructions", value => value.MapFrom(r => r.Instructions))
            .ForCtorParam("days", value => value.MapFrom(r => r.Days.OrderBy(d => d.Position)))
            .ForCtorParam("reviewOn", value => value.MapFrom(r => r.ReviewOn));
        CreateMap<StudentRoutineDay, RoutineDayResponse>()
            .ForCtorParam("name", value => value.MapFrom(d => d.Name))
            .ForCtorParam("instructions", value => value.MapFrom(d => d.Instructions))
            .ForCtorParam("exercises", value => value.MapFrom(d => d.Exercises.OrderBy(e => e.Position)));
        CreateMap<StudentRoutineExercise, RoutineExerciseResponse>()
            .ForCtorParam("name", value => value.MapFrom(e => e.Name))
            .ForCtorParam("sets", value => value.MapFrom(e => e.Sets))
            .ForCtorParam("repetitions", value => value.MapFrom(e => e.Repetitions))
            .ForCtorParam("durationSeconds", value => value.MapFrom(e => e.DurationSeconds))
            .ForCtorParam("restSeconds", value => value.MapFrom(e => e.RestSeconds))
            .ForCtorParam("notes", value => value.MapFrom(e => e.Notes))
            .ForCtorParam("videoId", value => value.MapFrom(e => e.VideoId));
    }
}
