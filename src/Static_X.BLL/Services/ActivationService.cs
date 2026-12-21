using System.Security.Cryptography;
using System.Text;
using BLL.Services.Interfaces;
using BLL.DTOs.Activations;
using DAL.Repositories.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace BLL;

// Validate activation requests and prepare tokens for creation and invitation reissue.
/// <summary>Validates activation requests and prepares protected invitations for persistence.</summary>
public sealed partial class ActivationService : IActivationService
{
    /// <summary>Validates authenticated acceptance of a personal invitation without receiving or replacing passwords.</summary>
    public async Task<ActivationResponse?> AcceptMembershipAsync(string accountId, string securityStamp, AcceptMembershipRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || string.IsNullOrWhiteSpace(securityStamp) || request is null ||
            string.IsNullOrWhiteSpace(request.Token) || request.Token.Length != 64 || !request.Token.All(Uri.IsHexDigit)) return null;
        Entity.Account? account;
        try { account = await repository.AcceptMembershipAsync(accountId, securityStamp, Hash(request.Token.ToUpperInvariant()), clock.GetUtcNow(), cancellationToken); }
        catch (DAL.Repositories.Exceptions.PlatformAccountMembershipException) { throw new BLL.Exceptions.PlatformTenantAccessException(); }
        return account?.GymId is int gym ? new ActivationResponse(gym) : null;
    }

    private readonly IActivationRepository repository;
    private readonly IDataProtectionProvider protection;
    private readonly IConfiguration configuration;
    private readonly TimeProvider clock;
    private readonly StudentDniLookup? dniLookup;

    /// <summary>Validates scope and returns a safe page of the latest persisted invitation states.</summary>
    public async Task<InvitationListResponse> ListInvitationsAsync(int gymId, Entity.AccountRole actorRole, Entity.AccountRole targetRole,
        InvitationListRequest request, CancellationToken ct = default)
    {
        ValidateInvitationAuthority(gymId, actorRole, targetRole);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Offset is < 0 or > 100000 || request.PageSize is < 1 or > 100) throw new ArgumentException("Invalid page.");
        var page = await repository.ListInvitationsAsync(gymId, targetRole, request.Offset, request.PageSize, ct);
        var now = clock.GetUtcNow();
        var items = page.Items.Select(i =>
        {
            var queued = new DateTimeOffset(DateTime.SpecifyKind(i.QueuedAt, DateTimeKind.Utc));
            var expires = new DateTimeOffset(DateTime.SpecifyKind(i.ExpiresAt, DateTimeKind.Utc));
            return new InvitationLifecycleResponse(i.AccountId, i.Email, i.Role,
                i.RevokedAt != null ? "Cancelled" : expires <= now ? "Expired" : "Pending", queued, expires, queued.AddHours(1),
                i.RevokedAt is DateTime revoked ? new DateTimeOffset(DateTime.SpecifyKind(revoked, DateTimeKind.Utc)) : null);
        }).ToArray();
        return new InvitationListResponse(items, page.TotalCount);
    }

    /// <summary>Validates authority and requests pending invitation revocation without changing the account or student record.</summary>
    public Task<bool> CancelInvitationAsync(int gymId, Entity.AccountRole actorRole, Entity.AccountRole targetRole, string accountId,
        CancellationToken ct = default)
    {
        if (accountId is null) throw new ArgumentException("Invalid invitation target.");
        ValidateInvitationAuthority(gymId, actorRole, targetRole, accountId);
        return repository.CancelInvitationAsync(gymId, accountId, targetRole, clock.GetUtcNow(), ct);
    }

    /// <summary>Generates a replacement link for an authorized target subject to the persisted resend interval.</summary>
    public async Task<bool> ResendInvitationAsync(int gymId, Entity.AccountRole actorRole, Entity.AccountRole targetRole, string accountId,
        CancellationToken ct = default)
    {
        if (accountId is null) throw new ArgumentException("Invalid invitation target.");
        ValidateInvitationAuthority(gymId, actorRole, targetRole, accountId);
        RequireKeyRing();
        var id = Guid.NewGuid();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var payload = protection.CreateProtector("Static-X.ActivationDelivery.v1", id.ToString("N")).Protect(token);
        var now = clock.GetUtcNow();
        try { return await repository.ResendInvitationAsync(gymId, accountId, targetRole, Hash(token), id, payload, now, now.AddHours(24), ct); }
        catch (DAL.Repositories.Models.InvitationCooldownException) { throw new BLL.Exceptions.InvitationCooldownException(); }
    }

    /// <summary>Requires a valid gym and the explicit permission matrix for the target role.</summary>
    private static void ValidateInvitationAuthority(int gymId, Entity.AccountRole actorRole, Entity.AccountRole targetRole, string? accountId = null)
    {
        if (!(actorRole == Entity.AccountRole.SuperAdmin && targetRole == Entity.AccountRole.GymAdmin ||
            actorRole == Entity.AccountRole.GymAdmin && (targetRole == Entity.AccountRole.Trainer || targetRole == Entity.AccountRole.Student) ||
            actorRole == Entity.AccountRole.Trainer && targetRole == Entity.AccountRole.Student)) throw new UnauthorizedAccessException();
        if (gymId <= 0 || accountId != null && (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450))
            throw new ArgumentException("Invalid invitation target.");
    }

    /// <summary>Receives persistence, token protection, configuration and the activation clock.</summary>
    public ActivationService(IActivationRepository repository, IDataProtectionProvider protection, IConfiguration configuration, TimeProvider clock,
        StudentDniLookup? dniLookup = null)
    {
        this.dniLookup = dniLookup;
        this.repository = repository;
        this.protection = protection;
        this.configuration = configuration;
        this.clock = clock;
    }

    /// <summary>Validates permissions and the explicit target before persisting a gym account invitation.</summary>
    public async Task<AccountInvitationResponse?> InviteAsync(int gymId, Entity.AccountRole actorRole, InviteAccountRequest request, CancellationToken ct = default,
        string? trainerId = null, Guid? revision = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        if ((actorRole == Entity.AccountRole.GymAdmin || actorRole == Entity.AccountRole.Trainer) && request.Role is null)
            throw new ArgumentException("Invalid invitation role.");
        if (!(actorRole == Entity.AccountRole.GymAdmin || actorRole == Entity.AccountRole.Trainer) ||
            !(request.Role == Entity.AccountRole.Trainer || request.Role == Entity.AccountRole.Student) ||
            actorRole == Entity.AccountRole.Trainer && request.Role != Entity.AccountRole.Student)
            throw new UnauthorizedAccessException();
        if (gymId <= 0 || string.IsNullOrWhiteSpace(request.Key) || request.Key.Length > 128 ||
            string.IsNullOrWhiteSpace(request.Email) || request.Email.Trim().Length > 256 ||
            !System.Net.Mail.MailAddress.TryCreate(request.Email.Trim(), out var address) || address.Address != request.Email.Trim() ||
            (request.Role == Entity.AccountRole.Student ? request.StudentId is <= 0 : request.StudentId is not null))
            throw new ArgumentException("Invalid invitation input.");
        var firstName = request.FirstName?.Trim();
        var lastName = request.LastName?.Trim();
        var hasName = !string.IsNullOrEmpty(firstName) && !string.IsNullOrEmpty(lastName);
        if (firstName?.Length > 100 || lastName?.Length > 100 || request.Role == Entity.AccountRole.Trainer && !hasName ||
            request.Role == Entity.AccountRole.Student && (request.StudentId is null ? !hasName : firstName is not null || lastName is not null))
            throw new ArgumentException("Invalid invitation names.");
        // Creating a ficha keeps the existing ficha-creation permission: GymAdmin only.
        var createsStudent = request.Role == Entity.AccountRole.Student && request.StudentId is null;
        if (createsStudent && actorRole != Entity.AccountRole.GymAdmin) throw new UnauthorizedAccessException();
        // A DNI belongs only to a newly created ficha; existing fichas keep their own DNI editing flow.
        if (!createsStudent && request.Dni is not null) throw new ArgumentException("Unexpected invitation DNI.");
        var dni = createsStudent ? (dniLookup ?? throw new BLL.Exceptions.StudentDniUnavailableException()).Require(gymId, request.Dni) : null;
        // A trainer invites only an existing ficha of its gym with a trusted membership revision.
        if (actorRole == Entity.AccountRole.Trainer && (string.IsNullOrWhiteSpace(trainerId) || trainerId.Length > 450 || revision is null || revision == Guid.Empty))
            throw new UnauthorizedAccessException();
        RequireKeyRing();
        var id = Guid.NewGuid();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var protectedToken = protection.CreateProtector("Static-X.ActivationDelivery.v1", id.ToString("N")).Protect(token);
        var now = clock.GetUtcNow();
        try
        {
            var account = actorRole == Entity.AccountRole.Trainer
                ? await repository.InviteStudentAsTrainerAsync(gymId, new Entity.TrainerStudentScope(trainerId!, revision!.Value), request.Key, request.Email.Trim(), request.StudentId!.Value,
                    Hash(token), id, protectedToken, now, now.AddHours(24), ct)
                : hasName
                ? await repository.InviteAsync(gymId, request.Key, request.Email.Trim(), request.Role, request.StudentId, firstName, lastName, dni,
                    Hash(token), id, protectedToken, now, now.AddHours(24), ct)
                : await repository.InviteAsync(gymId, request.Key, request.Email.Trim(), request.Role, request.StudentId,
                    Hash(token), id, protectedToken, now, now.AddHours(24), ct);
            return account is null ? null : new AccountInvitationResponse(account.Id);
        }
        catch (DAL.Repositories.Exceptions.PlatformAccountMembershipException) { throw new BLL.Exceptions.PlatformTenantAccessException(); }
        catch (DAL.Repositories.Exceptions.ProvisioningConflictException)
        {
            throw new BLL.Exceptions.ProvisioningConflictException();
        }
        catch (DAL.Repositories.Models.InvitationCooldownException) { throw new BLL.Exceptions.InvitationCooldownException(); }
        catch (DAL.Repositories.Exceptions.DuplicateStudentEmailException) { throw new BLL.Exceptions.StudentEmailConflictException(); }
        catch (DAL.Repositories.Exceptions.DuplicateStudentDniException) { throw new BLL.Exceptions.StudentDniConflictException(); }
    }

    // Validate data and the key ring, generate a token and request creation with its hash and protected copy.
    /// <summary>Validates provisioning data and persists an invitation with its protected token.</summary>
    public async Task<int> ProvisionAsync(ProvisionGymRequest request, CancellationToken ct = default)
    {
        RequireKeyRing();
        ArgumentNullException.ThrowIfNull(request);
        var key = request.Key;
        var gymName = request.GymName;
        var email = request.Email;
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128 || string.IsNullOrWhiteSpace(gymName)
            || gymName.Length > 200 || string.IsNullOrWhiteSpace(email) || email.Length > 256 ||
            !System.Net.Mail.MailAddress.TryCreate(email.Trim(), out var address) || address.Address != email.Trim())
            throw new ArgumentException("Invalid provisioning input.");

        var id = Guid.NewGuid();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var hash = Hash(token);
        var protectedToken = protection.CreateProtector("Static-X.ActivationDelivery.v1", id.ToString("N"))
            .Protect(token);
        var now = clock.GetUtcNow();
        try
        {
            return await repository.ProvisionAsync(key, gymName.Trim(), email.Trim(), hash, id,
                protectedToken, now, now.AddHours(24), ct);
        }
        catch (DAL.Repositories.Exceptions.PlatformAccountMembershipException) { throw new BLL.Exceptions.PlatformTenantAccessException(); }
        catch (DAL.Repositories.Exceptions.EmailAlreadyRegisteredException) { throw new BLL.Exceptions.EmailAlreadyRegisteredException(); }
        catch (DAL.Repositories.Exceptions.ProvisioningConflictException)
        {
            throw new BLL.Exceptions.ProvisioningConflictException();
        }
    }

    // Check token format and password presence before requesting activation using the token hash.
    /// <summary>Validates credentials and returns the gym of the account whose activation was confirmed.</summary>
    public async Task<ActivationResponse?> ActivateAsync(ActivateAccountRequest request, CancellationToken ct = default)
    {
        if (request is null) return null;
        var token = request.Token;
        var password = request.Password;
        if (string.IsNullOrWhiteSpace(token) || token.Length != 64 ||
            !token.All(Uri.IsHexDigit) || string.IsNullOrWhiteSpace(password))
            return null;
        Entity.Account? account;
        try { account = await repository.ActivateAsync(Hash(token.ToUpperInvariant()), password, clock.GetUtcNow(), ct); }
        catch (DAL.Repositories.Exceptions.PasswordRejectedException) { throw new BLL.Exceptions.PasswordRejectedException(); }
        return account?.GymId is int gymId && gymId > 0 ? new ActivationResponse(gymId) : null;
    }

    // Generate a new protected token and request invitation replacement for the specified account and gym.
    /// <summary>Reissues an invitation for the account and gym identified by the operator.</summary>
    public async Task<bool> ReissueAsync(int gymId, string accountId, CancellationToken ct = default)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450)
            throw new ArgumentException("A gym and account are required.");
        RequireKeyRing();
        var id = Guid.NewGuid();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var protectedToken = protection.CreateProtector("Static-X.ActivationDelivery.v1", id.ToString("N"))
            .Protect(token);
        var now = clock.GetUtcNow();
        try
        {
            return await repository.ReissueAsync(gymId, accountId, Hash(token), id, protectedToken,
            now, now.AddHours(24), ct);
        }
        catch (DAL.Repositories.Models.InvitationCooldownException) { throw new BLL.Exceptions.InvitationCooldownException(); }
    }

    /// <summary>Requires the configured key ring path to be absolute and identify an existing directory.</summary>
    private void RequireKeyRing()
    {
        var ring = configuration["Activation:KeyRingPath"];
        if (string.IsNullOrWhiteSpace(ring) || !Path.IsPathFullyQualified(ring) || !Directory.Exists(ring))
            throw new InvalidOperationException("A persistent activation key ring is required.");
    }

    /// <summary>Computes the SHA-256 hash of the ASCII token and represents it in hexadecimal.</summary>
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
