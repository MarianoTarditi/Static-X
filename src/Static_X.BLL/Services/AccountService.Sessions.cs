using BLL.DTOs.Accounts;

namespace BLL;

/// <summary>Manages personal login sessions independently of the selected gym.</summary>
public sealed partial class AccountService
{
    /// <summary>Checks whether an authenticated cookie still has a live session.</summary>
    public Task<bool> IsSessionActiveAsync(string accountId, string stamp, Guid sessionId, CancellationToken ct) =>
        sessionId == Guid.Empty || string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || string.IsNullOrWhiteSpace(stamp)
            ? Task.FromResult(false) : repository.IsSessionActiveAsync(accountId, stamp, sessionId, ct);

    /// <summary>Returns one page of active sessions and identifies the caller's session.</summary>
    public async Task<IReadOnlyList<AccountSessionResponse>> ListSessionsAsync(string accountId, string stamp, Guid currentId, int page, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        if (currentId == Guid.Empty) throw new UnauthorizedAccessException();
        var offset = ((long)page - 1) * 20;
        if (offset is < 0 or > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(page));
        var rows = await repository.ListSessionsAsync(accountId, stamp, (int)offset, ct);
        return rows.Select(row => new AccountSessionResponse(row.Id, DateTime.SpecifyKind(row.CreatedAtUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(row.ExpiresAtUtc, DateTimeKind.Utc), row.Id == currentId, row.DeviceLabel)).ToArray();
    }

    /// <summary>Closes every other active session of the authenticated person, keeping the calling one.</summary>
    public Task<int?> RevokeOtherSessionsAsync(string accountId, string stamp, Guid currentId, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        if (currentId == Guid.Empty) throw new UnauthorizedAccessException();
        return repository.RevokeOtherSessionsAsync(accountId, stamp, currentId, ct);
    }

    /// <summary>Closes an individual session owned by the authenticated person.</summary>
    public Task<bool> RevokeSessionAsync(string accountId, string stamp, Guid currentId, Guid targetId, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        if (currentId == Guid.Empty) throw new UnauthorizedAccessException();
        if (targetId == Guid.Empty) throw new ArgumentException("Invalid session identifier.", nameof(targetId));
        return repository.RevokeSessionAsync(accountId, stamp, currentId, targetId, ct);
    }
}
