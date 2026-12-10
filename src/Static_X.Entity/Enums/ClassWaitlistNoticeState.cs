namespace Entity;

public enum ClassWaitlistNoticeState
{
    Pending = 0,
    Processing = 1,
    Simulated = 2,
    Suppressed = 3,
    Exhausted = 4,
    DispatchStarted = 5,
    ProviderAccepted = 6,
    ProviderRejected = 7,
    DispatchAmbiguous = 8
}
