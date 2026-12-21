using BLL.DTOs.AccessControl;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates platform user administration: listing people, platform-wide blocking and platform administrator grants.</summary>
public sealed class PlatformUserService : IPlatformUserService
{
    private readonly IPlatformUserRepository repository;

    /// <summary>Receives the platform user repository.</summary>
    public PlatformUserService(IPlatformUserRepository repository)
    {
        this.repository = repository;
    }

    /// <summary>Validates the filter and page before listing people with their gym memberships.</summary>
    public async Task<PlatformUserListResponse> ListAsync(string actorAccountId, PlatformUserListRequest request, CancellationToken ct = default)
    {
        RequireAccountId(actorAccountId);
        ArgumentNullException.ThrowIfNull(request);
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || offset > int.MaxValue || request.Search?.Length > 100)
            throw new ArgumentException("Invalid page request.", nameof(request));
        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim().ToUpperInvariant();
        var page = await repository.ListAsync(search, (int)offset, request.PageSize, ct);
        var items = page.Items.Select(p => new PlatformUserResponse(p.AccountId, p.Email, p.FirstName, p.LastName, p.IsEnabled, p.EmailConfirmed,
            p.IsPlatformAdministrator, p.AccountId == actorAccountId,
            p.Memberships.Select(m => new PlatformUserMembershipResponse(m.GymId, m.GymName, m.Role, m.IsEnabled, m.IsBlocked)).ToArray())).ToArray();
        return new PlatformUserListResponse(items, request.Page, request.PageSize, page.TotalCount);
    }

    /// <summary>Blocks or restores a person on the whole platform, never the actor and never the last administrator.</summary>
    public async Task SetEnabledAsync(string actorAccountId, string accountId, bool enabled, CancellationToken ct = default)
    {
        RequireAccountId(actorAccountId);
        RequireAccountId(accountId);
        ThrowOnFailure(await repository.SetEnabledAsync(actorAccountId, accountId, enabled, ct));
    }

    /// <summary>Grants or revokes platform authority, never removing the actor's own or the last one.</summary>
    public async Task SetPlatformAdministratorAsync(string actorAccountId, string accountId, bool grant, CancellationToken ct = default)
    {
        RequireAccountId(actorAccountId);
        RequireAccountId(accountId);
        ThrowOnFailure(await repository.SetPlatformAdministratorAsync(actorAccountId, accountId, grant, ct));
    }

    /// <summary>Requires a bounded opaque account identifier.</summary>
    private static void RequireAccountId(string? accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450) throw new ArgumentException("Invalid account identifier.", nameof(accountId));
    }

    /// <summary>Turns a refused outcome into the matching exception.</summary>
    private static void ThrowOnFailure(AccessChangeOutcome outcome)
    {
        if (outcome == AccessChangeOutcome.Applied) return;
        if (outcome == AccessChangeOutcome.NotFound) throw new KeyNotFoundException();
        throw new AccessChangeRejectedException(outcome);
    }
}
