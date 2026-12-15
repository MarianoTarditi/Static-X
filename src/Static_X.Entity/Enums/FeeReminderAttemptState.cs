namespace Entity;

public enum FeeReminderAttemptState
{
    Pending = 0,
    Uncertain = 1,
    Simulated = 2,
    ScheduleChanged = 3,
    CoverageChanged = 4,
    VerificationChanged = 5,
    RecipientUnavailable = 6,
    Expired = 7,
    ProviderAccepted = 8,
    ProviderRejected = 9,
    DispatchAmbiguous = 10
}
