using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.AccessControl;

/// <summary>An optional email or name filter and a bounded page of person accounts.</summary>
public sealed class PlatformUserListRequest
{
    [StringLength(100)]
    public string? Search { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;

    public PlatformUserListRequest()
    {
    }
}
