namespace Entity;

public enum ReceptionReason
{
    InactiveStudent = 1,
    NoPayment = 2,
    CoverageNotStarted = 3,
    CoverageExpired = 4,
    PaidCoverage = 5,
    GracePeriod = 6,
    CoverageExpiringSoon = 7,
    AuthorizedException = 8,
    DayPass = 9
}
