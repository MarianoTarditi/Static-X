using BLL.DTOs.Accounts;

namespace BLL;

/// <summary>Validates personal profile edits without requiring a selected gym.</summary>
public sealed partial class AccountService
{
    /// <summary>Returns the display name only for the authenticated person.</summary>
    public async Task<PersonalProfileResponse?> ReadPersonalProfileAsync(string accountId, string stamp, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        var (found, name) = await repository.ReadDisplayNameAsync(accountId, stamp, ct);
        return found ? new PersonalProfileResponse(name) : null;
    }

    /// <summary>Normalizes the display name and returns it after a successful write.</summary>
    public async Task<PersonalProfileResponse?> UpdatePersonalProfileAsync(string accountId, string stamp, PersonalProfileRequest request, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        ArgumentNullException.ThrowIfNull(request);
        var name = request.DisplayName?.Trim();
        if (name is { Length: > 100 } || request.DisplayName?.Any(char.IsControl) == true)
            throw new ArgumentException("Invalid display name.", nameof(request));
        name = string.IsNullOrEmpty(name) ? null : name;
        return await repository.WriteDisplayNameAsync(accountId, stamp, name, ct) ? new PersonalProfileResponse(name) : null;
    }

    /// <summary>Requires the trusted identity and security stamp from the authenticated person.</summary>
    private static void ValidatePersonalProfileScope(string accountId, string stamp)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || string.IsNullOrWhiteSpace(stamp))
            throw new UnauthorizedAccessException();
    }
}
