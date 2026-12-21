namespace Entity;

/// <summary>Normalized roster criteria captured at a single reference time.</summary>
public sealed class StudentRosterQuery
{
    public StudentRosterQuery(bool? active, string? name, PaymentStatus? paymentStatus, StudentRosterAppAccessState? appAccessState,
        DateTime utcNow, DateOnly businessDate, DateOnly expiringBefore, int offset, int pageSize,
        StudentRosterSort? sort = null, bool descending = false)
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
        Sort = sort ?? StudentRosterSort.CoverageEnd;
        Descending = descending;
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
    public StudentRosterSort Sort { get; }
    public bool Descending { get; }
    public bool RoutineReviewDue { get; init; }
    public string? DniLookup { get; init; }
    /// <summary>True keeps fichas whose linked account accepted a Student membership at least once; false keeps the rest.</summary>
    public bool? Registered { get; init; }
    /// <summary>Optional assigned-trainer account identifier; keeps only fichas assigned to that trainer in the same gym.</summary>
    public string? AssignedTrainerId { get; init; }
    /// <summary>Optional routine presence filter: true keeps fichas with routines, false keeps fichas without any.</summary>
    public bool? HasRoutine { get; init; }
}
