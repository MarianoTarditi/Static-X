using AutoMapper;
using BLL.DTOs.Payments;
using Entity;

namespace BLL.Mappings;

/// <summary>Maps persisted payments and prices to responses without credentials or internal audit data.</summary>
public sealed class PaymentProfile : Profile
{
    /// <summary>Configures payment, transaction and price response constructors.</summary>
    public PaymentProfile()
    {
        CreateMap<FeeReminderActivityProjection, ReminderActivityItemResponse>()
            .ForCtorParam("status", options => options.MapFrom(row => ActivityStatus(row.State)))
            .ForCtorParam("omissionReason", options => options.MapFrom(row => ActivityOmissionReason(row.State)))
            .ForCtorParam("deliveryEvidence", options => options.MapFrom(row => ActivityDeliveryEvidence(row.DeliveryEvidence, row.StatusConflict)));
        CreateMap<PaymentReceiptProjection, PaymentReceiptResponse>()
            .ForCtorParam("registeredAt", options => options.MapFrom(row => row.RegisteredAt.ToUniversalTime()));
        CreateMap<RecentPaymentProjection, RecentPaymentResponse>()
            .ForCtorParam("id", o => o.MapFrom(p => p.Id))
            .ForCtorParam("studentId", o => o.MapFrom(p => p.StudentId))
            .ForCtorParam("studentName", o => o.MapFrom(p => p.StudentName))
            .ForCtorParam("amountCents", o => o.MapFrom(p => p.AmountCents))
            .ForCtorParam("method", o => o.MapFrom(p => p.Method))
            .ForCtorParam("paidOn", o => o.MapFrom(p => p.PaidOn))
            .ForCtorParam("registeredAt", o => o.MapFrom(p => p.RegisteredAt.ToUniversalTime()))
            .ForCtorParam("isVoid", o => o.MapFrom(p => p.IsVoid))
            .ForCtorParam("operatorDisplay", o => o.MapFrom(p => p.OperatorDisplay));
        CreateMap<Payment, PaymentResponse>()
            .ForMember(p => p.Audit, o => o.Ignore())
            .ForMember(p => p.RegisteredAt, o => o.Ignore())
            .ForCtorParam("id", o => o.MapFrom(p => p.Id))
            .ForCtorParam("sequence", o => o.MapFrom(p => p.Sequence))
            .ForCtorParam("priceId", o => o.MapFrom(p => p.PriceId))
            .ForCtorParam("amountCents", o => o.MapFrom(p => p.AmountCents))
            .ForCtorParam("paidOn", o => o.MapFrom(p => p.PaidOn))
            .ForCtorParam("method", o => o.MapFrom(p => p.Method))
            .ForCtorParam("extensionStart", o => o.MapFrom(p => p.ExtensionStart))
            .ForCtorParam("coverageStart", o => o.MapFrom(p => p.CoverageStart))
            .ForCtorParam("coverageEndExclusive", o => o.MapFrom(p => p.CoverageEndExclusive))
            .ForCtorParam("isVoid", o => o.MapFrom(p => p.VoidedAt != null));
        CreateMap<PaymentTransactionProjection, PaymentTransactionResponse>()
            .ForCtorParam("id", o => o.MapFrom(p => p.Id))
            .ForCtorParam("studentId", o => o.MapFrom(p => p.StudentId))
            .ForCtorParam("studentName", o => o.MapFrom(p => p.StudentName))
            .ForCtorParam("paidOn", o => o.MapFrom(p => p.PaidOn))
            .ForCtorParam("registeredAt", o => o.MapFrom(p => p.RegisteredAt.ToUniversalTime()))
            .ForCtorParam("method", o => o.MapFrom(p => p.Method))
            .ForCtorParam("amountCents", o => o.MapFrom(p => p.AmountCents))
            .ForCtorParam("isVoid", o => o.MapFrom(p => p.IsVoid));
        CreateMap<GymPassPrice, PassPriceResponse>()
            .ForCtorParam("id", o => o.MapFrom(p => p.Id))
            .ForCtorParam("amountCents", o => o.MapFrom(p => p.AmountCents))
            .ForCtorParam("effectiveFrom", o => o.MapFrom(p => p.EffectiveFrom));
    }

    /// <summary>Maps persisted attempt states to the public activity status codes.</summary>
    private static string ActivityStatus(FeeReminderAttemptState state) => state switch
    {
        FeeReminderAttemptState.Pending => "pending",
        FeeReminderAttemptState.Simulated => "simulated",
        FeeReminderAttemptState.Uncertain => "uncertain",
        FeeReminderAttemptState.ProviderAccepted => "accepted",
        FeeReminderAttemptState.ProviderRejected => "rejected",
        FeeReminderAttemptState.DispatchAmbiguous => "ambiguous",
        _ when ActivityOmissionReason(state) is not null => "omitted",
        _ => throw new ArgumentOutOfRangeException(nameof(state))
    };

    /// <summary>Summarizes provider status evidence as one public code, giving precedence to conflicts and failures.</summary>
    private static string? ActivityDeliveryEvidence(FeeReminderDeliveryEvidence evidence, bool conflict) =>
        conflict ? "conflict" :
        evidence.HasFlag(FeeReminderDeliveryEvidence.Failed) ? "failed" :
        evidence.HasFlag(FeeReminderDeliveryEvidence.Read) ? "read" :
        evidence.HasFlag(FeeReminderDeliveryEvidence.Delivered) ? "delivered" :
        evidence.HasFlag(FeeReminderDeliveryEvidence.Sent) ? "sent" : null;

    /// <summary>Returns a public reason code only for an omitted attempt.</summary>
    private static string? ActivityOmissionReason(FeeReminderAttemptState state) => state switch
    {
        FeeReminderAttemptState.ScheduleChanged => "scheduleChanged",
        FeeReminderAttemptState.CoverageChanged => "coverageChanged",
        FeeReminderAttemptState.VerificationChanged => "verificationChanged",
        FeeReminderAttemptState.RecipientUnavailable => "recipientUnavailable",
        FeeReminderAttemptState.Expired => "expired",
        _ => null
    };
}
