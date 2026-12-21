using Entity;

namespace DAL.Repositories.Interfaces;

public interface IActivationRepository
{
    Task<IReadOnlyDictionary<int, (string Name, string Email, bool AlreadyInvited)>> ReadStudentInvitationPreviewAsync(int gymId, string actorId, Guid revision, int[] studentIds, CancellationToken ct);
    Task<IReadOnlyDictionary<int, string>> ReadBulkInvitationTargetsAsync(int gymId, string actorId, Guid revision, int[] studentIds, CancellationToken ct);
    Task<Account?> InviteBulkStudentAsync(int gymId, string actorId, Guid revision, string key, string email, int studentId,
        string tokenHash, Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken ct);
    Task<Account?> AcceptMembershipAsync(string accountId, string securityStamp, string tokenHash, DateTimeOffset now,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    // Fail closed for older implementations; lifecycle support must be implemented explicitly.
    Task<DAL.Repositories.Models.InvitationLifecyclePage> ListInvitationsAsync(int gymId, AccountRole role, int offset, int pageSize,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> CancelInvitationAsync(int gymId, string accountId, AccountRole role, DateTimeOffset now,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> ResendInvitationAsync(int gymId, string accountId, AccountRole role, string tokenHash, Guid invitationId,
        string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<Account?> InviteAsync(int gymId, string key, string email, AccountRole role, int? studentId, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken);
    Task<Account?> InviteAsync(int gymId, string key, string email, AccountRole role, int? studentId, string? firstName, string? lastName, string? dniLookup, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<Account?> InviteStudentAsTrainerAsync(int gymId, TrainerStudentScope trainer, string key, string email, int studentId, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<int> ProvisionAsync(string key, string gymName, string email, string tokenHash,
        Guid invitationId, string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt,
        CancellationToken cancellationToken);
    Task<bool> IsAdministratorAssignedDirectlyAsync(int gymId, CancellationToken cancellationToken) => Task.FromResult(false);
    Task<int?> CreateOwnGymAsync(string accountId, string securityStamp, string key, string gymName, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    Task<Account?> ActivateAsync(string tokenHash, string password, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<bool> ReissueAsync(int gymId, string accountId, string tokenHash, Guid invitationId,
        string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken);
    Task<bool> ChangeAdministratorEmailAsync(int gymId, string accountId, string email, string tokenHash, Guid invitationId,
        string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
