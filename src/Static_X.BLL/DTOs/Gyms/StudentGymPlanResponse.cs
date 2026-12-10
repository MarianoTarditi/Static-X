namespace BLL.DTOs.Gyms;

/// <summary>Identifies the current plan selection on a student's ficha.</summary>
public sealed class StudentGymPlanResponse
{
    public int StudentId { get; }
    public GymPlanResponse? Plan { get; }

    public StudentGymPlanResponse(int studentId, GymPlanResponse? plan)
    { StudentId = studentId; Plan = plan; }
}
