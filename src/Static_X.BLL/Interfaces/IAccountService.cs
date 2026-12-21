using Entity;
using BLL.DTOs.Accounts;

namespace BLL.Services.Interfaces;

public interface IAccountService
{
    Task<bool> IsSessionActiveAsync(string accountId, string stamp, Guid sessionId, CancellationToken ct);
    Task<IReadOnlyList<AccountSessionResponse>> ListSessionsAsync(string accountId, string stamp, Guid currentId, int page, CancellationToken ct);
    Task<bool> RevokeSessionAsync(string accountId, string stamp, Guid currentId, Guid targetId, CancellationToken ct);
    Task<int?> RevokeOtherSessionsAsync(string accountId, string stamp, Guid currentId, CancellationToken ct) =>
        throw new NotSupportedException();
    Task<LoginEmailChangeStatus> RequestLoginEmailChangeAsync(string id, string stamp, RequestLoginEmailChange request, CancellationToken ct);
    Task<LoginEmailChangeStatus> ConfirmLoginEmailChangeAsync(string id, string stamp, ConfirmLoginEmailChange request, CancellationToken ct);
    Task<PersonalProfileResponse?> ReadPersonalProfileAsync(string accountId, string stamp, CancellationToken ct);
    Task<IReadOnlyList<MembershipResponse>> ListMembershipsAsync(string accountId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UnavailableMembershipResponse>> ListUnavailableMembershipsAsync(string accountId, CancellationToken cancellationToken = default);
    Task<AccountResponse?> SelectMembershipAsync(string accountId, int gymId, string securityStamp, CancellationToken cancellationToken = default);
    Task<TrainerListResponse> ListTrainersAsync(int gymId, AccountRole actorRole, TrainerListRequest request,
        CancellationToken cancellationToken = default);
    Task<bool> SetTrainerEnabledAsync(int gymId, AccountRole actorRole, string accountId, bool enabled,
        CancellationToken cancellationToken = default);
    Task<PersonNameResponse?> UpdatePersonalNameAsync(string accountId, string stamp, PersonNameRequest request, CancellationToken ct) =>
        throw new NotSupportedException();
    Task<ForgotPasswordResponse> ForgotAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default);
    Task<string?> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);
    Task<AccountResponse> CreateAsync(int gymId, CreateAccountRequest request, AccountRole role,
        CancellationToken cancellationToken = default);
    Task<AccountResponse?> FindByEmailAsync(int gymId, string email, CancellationToken cancellationToken = default);
    Task<AccountResponse?> SignInAsync(int? gymId, LoginRequest request,
        CancellationToken cancellationToken = default);
    Task<AccountResponse?> FindByIdAsync(int? gymId, string accountId, CancellationToken cancellationToken = default);
    Task<bool> ChangePasswordAsync(string accountId, ChangePasswordRequest request,
        CancellationToken cancellationToken = default);
}
