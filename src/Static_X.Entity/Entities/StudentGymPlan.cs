namespace Entity;

public sealed class StudentGymPlan
{
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public long PlanId { get; set; }
    public GymPlan Plan { get; set; } = null!;
}
