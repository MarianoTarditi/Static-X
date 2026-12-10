namespace BLL.DTOs.Reception;

/// <summary>Identifies an open visit that reception staff can close.</summary>
public sealed class ReceptionOccupantResponse
{
    public long VisitId { get; }
    public int StudentId { get; }
    public string StudentName { get; }
    public DateTimeOffset EnteredAt { get; }

    public ReceptionOccupantResponse(long visitId, int studentId, string studentName, DateTimeOffset enteredAt)
    {
        VisitId = visitId;
        StudentId = studentId;
        StudentName = studentName;
        EnteredAt = enteredAt;
    }
}
