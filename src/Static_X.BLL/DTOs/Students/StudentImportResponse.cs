namespace BLL.DTOs.Students;

/// <summary>Returns row results and the preview token used for confirmation.</summary>
public sealed class StudentImportResponse
{
    public StudentImportResponse(IReadOnlyList<StudentImportResult> rows, string? previewToken)
    {
        Rows = rows;
        PreviewToken = previewToken;
    }

    public IReadOnlyList<StudentImportResult> Rows { get; }
    public string? PreviewToken { get; }
}
