namespace BLL.DTOs.Activations;

public sealed class StudentInvitationPreviewResponse
{
    public StudentInvitationPreviewResponse(IReadOnlyList<StudentInvitationPreviewRow> rows, string previewToken)
    {
        Rows = rows;
        PreviewToken = previewToken;
    }

    public IReadOnlyList<StudentInvitationPreviewRow> Rows { get; }
    public string PreviewToken { get; }
}
