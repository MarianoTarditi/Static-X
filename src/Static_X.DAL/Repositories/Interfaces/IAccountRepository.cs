using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

// Gym IDs for lookups and provisioning must come from a trusted caller.
public interface IAccountRepository
{
    Task<bool> IsSessionActiveAsync(string accountId, string stamp, Guid sessionId, CancellationToken ct);
    Task<IReadOnlyList<AccountSession>> ListSessionsAsync(string accountId, string stamp, int offset, CancellationToken ct);
    Task<bool> RevokeSessionAsync(string accountId, string stamp, Guid currentId, Guid targetId, CancellationToken ct);
    Task<(LoginEmailChangeStatus Status, string? Token)> PrepareLoginEmailChangeAsync(string id, string stamp, string email,
        string password, DateTimeOffset now, CancellationToken ct);
    Task<LoginEmailChangeStatus> ConfirmLoginEmailChangeAsync(string id, string stamp, string email, string token,
        DateTimeOffset now, CancellationToken ct);
    Task<(bool Found, string? DisplayName)> ReadDisplayNameAsync(string accountId, string stamp, CancellationToken ct);
    Task<bool> WriteDisplayNameAsync(string accountId, string stamp, string? displayName, CancellationToken ct);
    Task<IReadOnlyList<MembershipOption>> ListMembershipsAsync(string accountId, CancellationToken cancellationToken);
    Task<Account?> SelectMembershipAsync(string accountId, int gymId, string securityStamp, CancellationToken cancellationToken);
    Task<TrainerAccountPage> ListTrainersAsync(int gymId, int offset, int pageSize, CancellationToken cancellationToken);
    Task<bool> SetTrainerEnabledAsync(int gymId, string accountId, bool enabled, CancellationToken cancellationToken);
    Task<PersonNameUpdateStatus> SetTrainerNameAsync(int gymId, string accountId, string firstName, string lastName,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    async Task<(bool Found, string? DisplayName, string FirstName, string LastName)> ReadPersonalProfileAsync(string accountId, string stamp,
        CancellationToken ct)
    {
        var (found, displayName) = await ReadDisplayNameAsync(accountId, stamp, ct);
        return (found, displayName, string.Empty, string.Empty);
    }
    Task<bool> WritePersonalNameAsync(string accountId, string stamp, string firstName, string lastName, CancellationToken ct) =>
        throw new NotSupportedException();
    Task EnqueueAsync(string email, DateTimeOffset now, CancellationToken cancellationToken);
    Task<string?> ResetAsync(string token, string password, DateTimeOffset now, CancellationToken cancellationToken);
    Task CleanupAsync(DateTimeOffset now, CancellationToken cancellationToken);
    Task<PasswordRecoveryDelivery?> LeaseDueAsync(DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> FreezeDeliveryAsync(PasswordRecoveryDelivery delivery, string protectedSnapshot, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> IsCurrentAsync(PasswordRecoveryDelivery delivery, DateTimeOffset now, CancellationToken cancellationToken);
    Task CompleteAsync(PasswordRecoveryDelivery delivery, DateTimeOffset now, bool accepted, CancellationToken cancellationToken);
    Task<Account> CreateAsync(int gymId, string email, string password, AccountRole role,
        CancellationToken cancellationToken);
    Task<Account?> FindByEmailAsync(int gymId, string email, CancellationToken cancellationToken);
    Task<Account?> FindByIdAsync(int? gymId, string accountId, CancellationToken cancellationToken);
    Task<Account?> SignInAsync(int? gymId, string email, string password, CancellationToken cancellationToken);
    Task<bool> ChangePasswordAsync(string accountId, string currentPassword, string newPassword,
        CancellationToken cancellationToken);
}
