using AutoMapper;
using BLL.DTOs.Students;
using Entity;

namespace BLL.Mappings;

/// <summary>Maps video library entries without exposing private references.</summary>
public sealed class VideoProfile : Profile
{
    /// <summary>Configures explicit constructor parameters for the public response.</summary>
    public VideoProfile()
    {
        CreateMap<LibraryVideo, VideoResponse>()
            .ForCtorParam("id", o => o.MapFrom(v => v.Id))
            .ForCtorParam("revision", o => o.MapFrom(v => v.Revision))
            .ForCtorParam("title", o => o.MapFrom(v => v.Title))
            .ForCtorParam("category", o => o.MapFrom(v => v.Category))
            .ForCtorParam("description", o => o.MapFrom(v => v.Description))
            .ForCtorParam("length", o => o.MapFrom(v => v.Length));
    }
}
