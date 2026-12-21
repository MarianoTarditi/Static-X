using AutoMapper;
using BLL.DTOs.Accounts;
using BLL.DTOs.Gyms;
using Entity;

namespace BLL.Mappings;

/// <summary>Defines public account responses and administrative trainer projections without credentials.</summary>
public sealed class AccountProfile : Profile
{
    /// <summary>Configures response constructors from persisted accounts and safe projections.</summary>
    public AccountProfile()
    {
        CreateMap<MembershipOption, MembershipResponse>()
            .ForCtorParam("gymId", options => options.MapFrom(source => source.GymId))
            .ForCtorParam("gymName", options => options.MapFrom(source => source.GymName))
            .ForCtorParam("role", options => options.MapFrom(source => source.Role));
        CreateMap<UnavailableMembershipOption, UnavailableMembershipResponse>()
            .ForCtorParam("gymId", options => options.MapFrom(source => source.GymId))
            .ForCtorParam("gymName", options => options.MapFrom(source => source.GymName))
            .ForCtorParam("role", options => options.MapFrom(source => source.Role))
            .ForCtorParam("status", options => options.MapFrom(source => source.Status.ToString()));
        CreateMap<Account, AccountResponse>()
            .ForCtorParam("Id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("GymId", options => options.MapFrom(source => source.GymId))
            .ForCtorParam("Email", options => options.MapFrom(source => source.Email))
            .ForCtorParam("Role", options => options.MapFrom(source => source.Role));
        CreateMap<TrainerAccountProjection, TrainerResponse>()
            .ForCtorParam("accountId", options => options.MapFrom(source => source.AccountId))
            .ForCtorParam("email", options => options.MapFrom(source => source.Email))
            .ForCtorParam("isEnabled", options => options.MapFrom(source => source.IsEnabled))
            .ForCtorParam("emailConfirmed", options => options.MapFrom(source => source.EmailConfirmed))
            .ForCtorParam("activatedAt", options => options.MapFrom(source => Utc(source.ActivatedAt)))
            .ForCtorParam("lastInvitedAt", options => options.MapFrom(source => Utc(source.LastInvitedAt)))
            .ForCtorParam("deactivatedAt", options => options.MapFrom(source => Utc(source.DeactivatedAt)))
            .ForCtorParam("firstName", options => options.MapFrom(source => source.FirstName))
            .ForCtorParam("lastName", options => options.MapFrom(source => source.LastName))
            .ForCtorParam("assignedStudentCount", options => options.MapFrom(source => source.AssignedStudentCount))
            .ForCtorParam("isAccepted", options => options.MapFrom(source => source.IsAccepted))
            .ForCtorParam("isBlocked", options => options.MapFrom(source => source.IsBlocked));
    }

    /// <summary>Marks a persisted UTC timestamp as UTC without shifting it.</summary>
    private static DateTimeOffset? Utc(DateTime? value) =>
        value is DateTime utc ? new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)) : null;
}
