namespace BLL.DTOs.Classes;

public sealed class ClassScheduleRequest
{
    public string? Name { get; set; }
    public string? TrainerAccountId { get; set; }
    public string? StartsAt { get; set; }
    public string? EndsAt { get; set; }
    public int Capacity { get; set; }
    public string? Room { get; set; }

    public ClassScheduleRequest()
    {
    }
}
