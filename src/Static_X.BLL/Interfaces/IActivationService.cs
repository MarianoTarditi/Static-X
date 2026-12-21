using BLL.DTOs.Activations;

namespace BLL.Services.Interfaces;

public interface IActivationService
{
    Task<StudentInvitationPreviewResponse> PreviewStudentInvitationsAsync(int gymId, string actorId, Guid revision, BulkStudentInvitationRequest request, CancellationToken ct);
    Task<IReadOnlyList<BulkStudentInvitationResult>> InviteStudentsAsync(int gymId, string actorId, Guid revision, BulkStudentInvitationRequest request, CancellationToken ct);
    Task<ActivationResponse?> AcceptMembershipAsync(string accountId, string securityStamp, AcceptMembershipRequest request,
        CancellationToken cancellationToken = default);
    Task<InvitationListResponse> ListInvitationsAsync(int gymId, Entity.AccountRole actorRole, Entity.AccountRole targetRole,
        InvitationListRequest request, CancellationToken ct = default);
    Task<bool> CancelInvitationAsync(int gymId, Entity.AccountRole actorRole, Entity.AccountRole targetRole, string accountId,
        CancellationToken ct = default);
    Task<bool> ResendInvitationAsync(int gymId, Entity.AccountRole actorRole, Entity.AccountRole targetRole, string accountId,
        CancellationToken ct = default);
    Task<AccountInvitationResponse?> InviteAsync(int gymId, Entity.AccountRole actorRole, InviteAccountRequest request, CancellationToken ct = default,
        string? trainerId = null, Guid? revision = null);
    Task<int> ProvisionAsync(ProvisionGymRequest request, CancellationToken ct = default);
    Task<bool> IsAdministratorAssignedDirectlyAsync(int gymId, CancellationToken ct = default) => Task.FromResult(false);
    Task<int?> CreateOwnGymAsync(string accountId, string securityStamp, CreateOwnGymRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException();
    Task<ActivationResponse?> ActivateAsync(ActivateAccountRequest request, CancellationToken ct = default);
    Task<bool> ReissueAsync(int gymId, string accountId, CancellationToken ct = default);
    Task<bool> ChangeAdministratorEmailAsync(int gymId, string accountId, ChangeAdministratorEmailRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException();
}
