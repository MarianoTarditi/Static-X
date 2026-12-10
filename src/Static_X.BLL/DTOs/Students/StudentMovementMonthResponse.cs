namespace BLL.DTOs.Students;

/// <summary>Contains monthly registration, deactivation, and reactivation counts.</summary>
public sealed class StudentMovementMonthResponse
{
    public StudentMovementMonthResponse(DateOnly from, DateOnly to, long registrations, long deactivations, long reactivations)
    {
        From = from;
        To = to;
        Registrations = registrations;
        Deactivations = deactivations;
        Reactivations = reactivations;
    }

    public DateOnly From { get; }
    public DateOnly To { get; }
    public long Registrations { get; }
    public long Deactivations { get; }
    public long Reactivations { get; }
    public long NetActiveChange => Registrations + Reactivations - Deactivations;
}
