using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Reception;

/// <summary>Specifies bounded pagination for reception history.</summary>
public sealed class ReceptionHistoryRequest
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; }

    [Range(1, 100)]
    public int PageSize { get; init; }

    public ReceptionHistoryRequest()
    {
        Page = 1;
        PageSize = 20;
    }
}
