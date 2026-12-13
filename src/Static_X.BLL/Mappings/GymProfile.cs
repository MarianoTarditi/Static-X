using AutoMapper;
using BLL.DTOs.Gyms;
using Entity;

namespace BLL.Mappings;

/// <summary>Defines mappings from persisted gyms to business responses.</summary>
public sealed class GymProfile : Profile
{
    /// <summary>Configures response constructor parameters without applying business rules.</summary>
    public GymProfile()
    {
        CreateMap<GymPlan, GymPlanResponse>()
            .ForCtorParam("id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("name", options => options.MapFrom(source => source.Name))
            .ForCtorParam("description", options => options.MapFrom(source => source.Description))
            .ForCtorParam("archivedAt", options => options.MapFrom(source => source.ArchivedAt))
            .ForCtorParam("weeklyBookingLimit", options => options.MapFrom(source => source.WeeklyBookingLimit));
        CreateMap<GymAdministratorProjection, GymAdministratorResponse>()
            .ForCtorParam("accountId", options => options.MapFrom(source => source.AccountId))
            .ForCtorParam("gymId", options => options.MapFrom(source => source.GymId))
            .ForCtorParam("email", options => options.MapFrom(source => source.Email))
            .ForCtorParam("emailConfirmed", options => options.MapFrom(source => source.EmailConfirmed))
            .ForCtorParam("isAccepted", options => options.MapFrom(source => source.IsAccepted))
            .ForCtorParam("isEnabled", options => options.MapFrom(source => source.IsEnabled))
            .ForCtorParam("isBlocked", options => options.MapFrom(source => source.IsBlocked));
        CreateMap<GymLogo, GymLogoResponse>()
            .ForCtorParam("content", options => options.MapFrom(source => source.Content))
            .ForCtorParam("mediaType", options => options.MapFrom(source => source.MediaType));
        CreateMap<Gym, GymProfileSettingsResponse>()
            .ForCtorParam("displayName", options => options.MapFrom(source => source.DisplayName))
            .ForCtorParam("effectiveDisplayName", options => options.MapFrom(source => source.DisplayName ?? source.Name))
            .ForCtorParam("address", options => options.MapFrom(source => source.Address))
            .ForCtorParam("phone", options => options.MapFrom(source => source.Phone))
            .ForCtorParam("contactEmail", options => options.MapFrom(source => source.ContactEmail));
        CreateMap<Gym, GymResponse>()
            .ForCtorParam("id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("nombre", options => options.MapFrom(source => source.Name))
            .ForCtorParam("isEnabled", options => options.MapFrom(source => source.IsEnabled));
        CreateMap<GymTrialRequest, GymTrialRequestResponse>()
            .ForCtorParam("createdAt", options => options.MapFrom(row => new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAtUtc, DateTimeKind.Utc))));

        CreateMap<GymSubscriptionEntry, GymSubscriptionEntryResponse>()
            .ForCtorParam("id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("kind", options => options.MapFrom(source => source.Kind))
            .ForCtorParam("amountCents", options => options.MapFrom(source => source.AmountCents))
            .ForCtorParam("periodSequence", options => options.MapFrom(source => source.PeriodSequence))
            .ForCtorParam("actorId", options => options.MapFrom(source => source.ActorId))
            .ForCtorParam("debtCents", options => options.MapFrom(source => source.ResultDebtCents))
            .ForCtorParam("recordedAt", options => options.MapFrom(source => new DateTimeOffset(DateTime.SpecifyKind(source.RecordedAtUtc, DateTimeKind.Utc))))
            .ForCtorParam("periodStart", options => options.MapFrom(source => source.PeriodStartUtc.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(source.PeriodStartUtc.Value, DateTimeKind.Utc)) : (DateTimeOffset?)null))
            .ForCtorParam("periodEnd", options => options.MapFrom(source => source.PeriodEndUtc.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(source.PeriodEndUtc.Value, DateTimeKind.Utc)) : (DateTimeOffset?)null))
            .ForCtorParam("receivedAt", options => options.MapFrom(source => source.ReceivedAtUtc.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(source.ReceivedAtUtc.Value, DateTimeKind.Utc)) : (DateTimeOffset?)null));
    }
}
