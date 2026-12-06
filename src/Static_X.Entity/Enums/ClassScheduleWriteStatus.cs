namespace Entity;

public enum ClassScheduleWriteStatus
{
    Saved,
    Forbidden,
    NotFound,
    TrainerUnavailable,
    Overlap,
    Conflict,
    ActiveBookings
}
