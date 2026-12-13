namespace BLL.DTOs.Activations;

public sealed class StudentInvitationPreviewRow
{
    public StudentInvitationPreviewRow(int studentId, string? name, string? email, string status)
    {
        StudentId = studentId;
        Name = name;
        Email = email;
        Status = status;
    }

    public int StudentId { get; }
    public string? Name { get; }
    public string? Email { get; }
    public string Status { get; }
}
