namespace BLL.DTOs.Students;

/// <summary>Identifies the fichas selected for an Excel export.</summary>
public sealed class ExportStudentsRequest
{
    public ExportStudentsRequest() { }

    public int[]? StudentIds { get; init; }
}
