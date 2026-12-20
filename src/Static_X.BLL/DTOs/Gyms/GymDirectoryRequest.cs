using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Gyms;

/// <summary>Page bounds and optional whitelisted sort for the administrative gym list.</summary>
public sealed class GymDirectoryRequest
{
    public GymDirectoryRequest() { }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;

    /// <summary>Optional sort key: name, status or price. Absent keeps the identifier order.</summary>
    [StringLength(16)]
    public string? Sort { get; init; }

    /// <summary>Optional sort direction: asc (default) or desc.</summary>
    [StringLength(4)]
    public string? Direction { get; init; }
}
