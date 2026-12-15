namespace Entity;

public sealed class FeeReminderSchedule
{
    public FeeReminderSchedule() { }

    public int GymId { get; init; }
    public bool BeforeEnabled { get; set; } = true;
    public TimeOnly BeforeTime { get; set; } = new(9, 0);
    public bool DueEnabled { get; set; } = true;
    public TimeOnly DueTime { get; set; } = new(9, 0);
    public bool OverdueEnabled { get; set; } = true;
    public TimeOnly OverdueTime { get; set; } = new(9, 0);
}
