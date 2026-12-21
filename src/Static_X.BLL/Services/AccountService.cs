using AutoMapper;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;
using BLL.DTOs.Accounts;
using Microsoft.AspNetCore.DataProtection;

namespace BLL;

/// <summary>Validates accounts and coordinates authentication, recovery and gym-scoped trainer administration.</summary>
public sealed partial class AccountService : IAccountService
{
    /// <summary>Lists only the authenticated person's eligible memberships through public projections.</summary>
    public async Task<IReadOnlyList<MembershipResponse>> ListMembershipsAsync(string accountId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450) throw new ArgumentException("Invalid person.");
        return mapper.Map<MembershipResponse[]>(await repository.ListMembershipsAsync(accountId, cancellationToken));
    }

    /// <summary>Lists the authenticated person's accepted memberships in gyms pending activation or suspended; never selectable.</summary>
    public async Task<IReadOnlyList<UnavailableMembershipResponse>> ListUnavailableMembershipsAsync(string accountId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450) throw new ArgumentException("Invalid person.");
        return mapper.Map<UnavailableMembershipResponse[]>(await repository.ListUnavailableMembershipsAsync(accountId, cancellationToken));
    }

    /// <summary>Selects an eligible owned membership without accepting client roles or credentials; platform administrators are refused.</summary>
    public async Task<AccountResponse?> SelectMembershipAsync(string accountId, int gymId, string securityStamp, CancellationToken cancellationToken = default)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || string.IsNullOrWhiteSpace(securityStamp)) return null;
        // Platform administrators only oversee gyms and their subscriptions; they never enter a tenant context.
        if ((await repository.FindByIdAsync(null, accountId, cancellationToken))?.IsPlatformAdministrator == true)
            throw new BLL.Exceptions.PlatformTenantAccessException();
        return mapper.Map<AccountResponse?>(await repository.SelectMembershipAsync(accountId, gymId, securityStamp, cancellationToken));
    }
    private readonly IAccountRepository repository;
    private readonly IMapper mapper;
    private readonly IDataProtectionProvider protection;
    private readonly IConfiguration configuration;
    private readonly TimeProvider clock;

    /// <summary>Receives account persistence, public mapping, protection, configuration and the recovery clock.</summary>
    public AccountService(IAccountRepository repository, IMapper mapper, IDataProtectionProvider protection,
        IConfiguration configuration, TimeProvider clock, BLL.Interfaces.ILoginEmailChangeSender? loginEmailChangeSender = null)
    {
        this.repository = repository;
        this.mapper = mapper;
        this.protection = protection;
        this.configuration = configuration;
        this.clock = clock;
        this.loginEmailChangeSender = loginEmailChangeSender;
    }

    /// <summary>Validates the gym, role and credentials before requesting account creation.</summary>
    public async Task<AccountResponse> CreateAsync(int gymId, CreateAccountRequest request, AccountRole role,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        ArgumentNullException.ThrowIfNull(request);
        if (role is null || role == AccountRole.SuperAdmin)
            throw new ArgumentOutOfRangeException(nameof(role));
        if (string.IsNullOrWhiteSpace(request.Password))
            throw new ArgumentException("A password is required.", "password");
        return mapper.Map<AccountResponse>(await repository.CreateAsync(gymId, RequiredEmail(request.Email), request.Password, role, cancellationToken));
    }

    /// <summary>Validates the gym and email before finding an account within that gym.</summary>
    public async Task<AccountResponse?> FindByEmailAsync(int gymId, string email, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        return mapper.Map<AccountResponse?>(await repository.FindByEmailAsync(gymId, RequiredEmail(email), cancellationToken));
    }

    /// <summary>Validates global person credentials without using the legacy selector to grant a gym context.</summary>
    public async Task<AccountResponse?> SignInAsync(int? gymId, LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        if (gymId <= 0 || request is null || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return null;
        // The legacy selector is ignored by persistence; only verified person credentials and live memberships select authority.
        try { return mapper.Map<AccountResponse?>(await repository.SignInAsync(gymId, request.Email.Trim(), request.Password, cancellationToken)); }
        catch (DAL.Repositories.Exceptions.AccountUnenrolledException) { throw new BLL.Exceptions.AccountUnenrolledException(); }
    }

    /// <summary>Queries a confirmed account within the global or specified trusted gym scope.</summary>
    public async Task<AccountResponse?> FindByIdAsync(int? gymId, string accountId, CancellationToken cancellationToken = default)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(accountId))
            return null;

        return mapper.Map<AccountResponse?>(await repository.FindByIdAsync(gymId, accountId, cancellationToken));
    }

    /// <summary>Validates passwords and requests a change for the authenticated person without selecting a gym.</summary>
    public Task<bool> ChangePasswordAsync(string accountId, ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || request is null ||
            string.IsNullOrWhiteSpace(request.CurrentPassword) || string.IsNullOrWhiteSpace(request.NewPassword))
            return Task.FromResult(false);

        return repository.ChangePasswordAsync(accountId, request.CurrentPassword, request.NewPassword, cancellationToken);
    }

    /// <summary>Validates email and dependencies and requests person-wide recovery without selecting a gym.</summary>
    public async Task<ForgotPasswordResponse> ForgotAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null || request.GymId <= 0 || string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 256 ||
            !System.Net.Mail.MailAddress.TryCreate(request.Email.Trim(), out var email) || email.Address != request.Email.Trim())
            throw new ArgumentException("Invalid recovery request.");
        var ring = configuration["Activation:KeyRingPath"];
        if (string.IsNullOrWhiteSpace(ring) || !Path.IsPathFullyQualified(ring) || !Directory.Exists(ring))
            throw new InvalidOperationException("Persistent recovery keys are unavailable.");
        // Exercise the same key dependency before any account-dependent branch, including unknown addresses.
        var probe = protection.CreateProtector("Static-X.PasswordRecovery.Readiness.v1");
        if (probe.Unprotect(probe.Protect("ready")) != "ready")
            throw new InvalidOperationException("Recovery protection is unavailable.");
        // The legacy optional selector is validated for compatibility but never chooses a credential.
        await repository.EnqueueAsync(request.Email.Trim(), clock.GetUtcNow(), cancellationToken);
        return new ForgotPasswordResponse();
    }

    /// <summary>Rejects invalid input and requests atomic token consumption and Identity updates.</summary>
    public Task<string?> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 8192 ||
            string.IsNullOrWhiteSpace(request.NewPassword))
            return Task.FromResult<string?>(null);
        return ResetCoreAsync(request.Token, request.NewPassword, cancellationToken);
    }

    /// <summary>Consumes the recovery request and translates a password-policy refusal into the business exception.</summary>
    private async Task<string?> ResetCoreAsync(string token, string password, CancellationToken cancellationToken)
    {
        try { return await repository.ResetAsync(token, password, clock.GetUtcNow(), cancellationToken); }
        catch (DAL.Repositories.Exceptions.PasswordRejectedException) { throw new BLL.Exceptions.PasswordRejectedException(); }
    }

    /// <summary>Validates authority and bounds and maps the persisted trainer page without credentials.</summary>
    public async Task<TrainerListResponse> ListTrainersAsync(int gymId, AccountRole actorRole, TrainerListRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateTrainerActor(gymId, actorRole);
        ArgumentNullException.ThrowIfNull(request);
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || offset > int.MaxValue)
            throw new ArgumentException("Invalid page request.", nameof(request));
        cancellationToken.ThrowIfCancellationRequested();
        var page = await repository.ListTrainersAsync(gymId, (int)offset, request.PageSize, cancellationToken);
        return new TrainerListResponse(mapper.Map<TrainerResponse[]>(page.Items), request.Page, request.PageSize, page.TotalCount);
    }

    /// <summary>Validates the administrator and opaque identifier before changing a gym trainer's access.</summary>
    public Task<bool> SetTrainerEnabledAsync(int gymId, AccountRole actorRole, string accountId, bool enabled,
        CancellationToken cancellationToken = default)
    {
        ValidateTrainerActor(gymId, actorRole);
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450)
            throw new ArgumentException("Invalid account identifier.", nameof(accountId));
        cancellationToken.ThrowIfCancellationRequested();
        return repository.SetTrainerEnabledAsync(gymId, accountId, enabled, cancellationToken);
    }

    /// <summary>Requires an administrator role and a valid trusted gym for trainer administration.</summary>
    private static void ValidateTrainerActor(int gymId, AccountRole actorRole)
    {
        if (actorRole != AccountRole.GymAdmin) throw new UnauthorizedAccessException();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
    }

    /// <summary>Requires a nonempty email and trims surrounding whitespace.</summary>
    private static string RequiredEmail(string? email) =>
        string.IsNullOrWhiteSpace(email)
            ? throw new ArgumentException("An email is required.", nameof(email))
            : email.Trim();
}
