using AutoMapper;
using BLL.DTOs.Gyms;
using Entity;

namespace BLL.Mappings;

/// <summary>Define la conversión de gimnasios persistidos a sus respuestas de negocio.</summary>
public sealed class GymProfile : Profile
{
    /// <summary>Configura los parámetros del constructor de la respuesta sin aplicar reglas de negocio.</summary>
    public GymProfile()
    {
        CreateMap<GymAdministratorProjection, GymAdministratorResponse>()
            .ForCtorParam("accountId", options => options.MapFrom(source => source.AccountId))
            .ForCtorParam("gymId", options => options.MapFrom(source => source.GymId))
            .ForCtorParam("email", options => options.MapFrom(source => source.Email))
            .ForCtorParam("emailConfirmed", options => options.MapFrom(source => source.EmailConfirmed))
            .ForCtorParam("isAccepted", options => options.MapFrom(source => source.IsAccepted))
            .ForCtorParam("isEnabled", options => options.MapFrom(source => source.IsEnabled))
            .ForCtorParam("isBlocked", options => options.MapFrom(source => source.IsBlocked));
        CreateMap<Gym, GymResponse>()
            .ForCtorParam("id", options => options.MapFrom(source => source.Id))
            .ForCtorParam("nombre", options => options.MapFrom(source => source.Name))
            .ForCtorParam("isEnabled", options => options.MapFrom(source => source.IsEnabled));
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
