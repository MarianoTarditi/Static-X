namespace Entity;

public sealed class StudentMovementMonth
{
    public StudentMovementMonth(int year, int month, long registrations, long deactivations, long reactivations)
    {
        Year = year;
        Month = month;
        Registrations = registrations;
        Deactivations = deactivations;
        Reactivations = reactivations;
    }

    public int Year { get; }
    public int Month { get; }
    public long Registrations { get; }
    public long Deactivations { get; }
    public long Reactivations { get; }
}
