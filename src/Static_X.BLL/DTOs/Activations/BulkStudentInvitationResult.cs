namespace BLL.DTOs.Activations;

/// <summary>Reports the outcome of processing one student ficha.</summary>
public sealed class BulkStudentInvitationResult
{
    public BulkStudentInvitationResult(int studentId, string status)
    {
        StudentId = studentId;
        Status = status;
    }

    public int StudentId { get; }
    public string Status { get; }
}
