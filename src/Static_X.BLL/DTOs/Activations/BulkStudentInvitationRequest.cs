namespace BLL.DTOs.Activations;

/// <summary>Identifies a retriable batch of selected student fichas.</summary>
public sealed class BulkStudentInvitationRequest
{
    public BulkStudentInvitationRequest() { }

    public Guid BatchId { get; init; }
    public int[]? StudentIds { get; init; }
    public string? PreviewToken { get; init; }
}
