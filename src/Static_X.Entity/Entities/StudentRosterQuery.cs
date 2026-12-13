namespace Entity;

/// <summary>Normalized roster criteria captured at a single reference time.</summary>
public sealed class StudentRosterQuery
{
    public StudentRosterQuery(bool? active, string? name, PaymentStatus? paymentStatus, StudentRosterAppAccessState? appAccessState,
        DateTime utcNow, DateOnly businessDate, DateOnly expiringBefore, int offset, int pageSize)
    {
        Active = active;
        Name = name;
        PaymentStatus = paymentStatus;
        AppAccessState = appAccessState;
        UtcNow = utcNow;
        BusinessDate = businessDate;
        ExpiringBefore = expiringBefore;
        Offset = offset;
        PageSize = pageSize;
    }

    public bool? Active { get; }
    public string? Name { get; }
    public PaymentStatus? PaymentStatus { get; }
    public StudentRosterAppAccessState? AppAccessState { get; }
    public DateTime UtcNow { get; }
    public DateOnly BusinessDate { get; }
    public DateOnly ExpiringBefore { get; }
    public int Offset { get; }
    public int PageSize { get; }
    public bool RoutineReviewDue { get; init; }
}
