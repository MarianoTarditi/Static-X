using BLL.DTOs.Accounts;
using Entity;

namespace BLL;

/// <summary>Validates personal profile and person name edits without requiring a selected gym.</summary>
public sealed partial class AccountService
{
    /// <summary>Returns the display name and person names only for the authenticated person.</summary>
    public async Task<PersonalProfileResponse?> ReadPersonalProfileAsync(string accountId, string stamp, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        var (found, name, firstName, lastName) = await repository.ReadPersonalProfileAsync(accountId, stamp, ct);
        return found ? new PersonalProfileResponse(name, firstName, lastName) : null;
    }

    /// <summary>Normalizes the display name and returns the persisted profile after a successful write.</summary>
    public async Task<PersonalProfileResponse?> UpdatePersonalProfileAsync(string accountId, string stamp, PersonalProfileRequest request, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        ArgumentNullException.ThrowIfNull(request);
        var name = request.DisplayName?.Trim();
        if (name is { Length: > 100 } || request.DisplayName?.Any(char.IsControl) == true)
            throw new ArgumentException("Invalid display name.", nameof(request));
        name = string.IsNullOrEmpty(name) ? null : name;
        if (!await repository.WriteDisplayNameAsync(accountId, stamp, name, ct)) return null;
        return await ReadPersonalProfileAsync(accountId, stamp, ct);
    }

    /// <summary>Validates and writes the authenticated person's own first and last name.</summary>
    public async Task<PersonNameResponse?> UpdatePersonalNameAsync(string accountId, string stamp, PersonNameRequest request, CancellationToken ct)
    {
        ValidatePersonalProfileScope(accountId, stamp);
        var (firstName, lastName) = NormalizePersonName(request);
        return await repository.WritePersonalNameAsync(accountId, stamp, firstName, lastName, ct)
            ? new PersonNameResponse(firstName, lastName) : null;
    }

    /// <summary>Validates the administrator and target before naming a Trainer owned only by this gym.</summary>
    public Task<PersonNameUpdateStatus> SetTrainerNameAsync(int gymId, AccountRole actorRole, string accountId, PersonNameRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateTrainerActor(gymId, actorRole);
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450)
            throw new ArgumentException("Invalid account identifier.", nameof(accountId));
        var (firstName, lastName) = NormalizePersonName(request);
        cancellationToken.ThrowIfCancellationRequested();
        return repository.SetTrainerNameAsync(gymId, accountId, firstName, lastName, cancellationToken);
    }

    /// <summary>Trims both names and requires each to be present, printable and at most 100 characters.</summary>
    private static (string FirstName, string LastName) NormalizePersonName(PersonNameRequest? request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var firstName = request.FirstName?.Trim();
        var lastName = request.LastName?.Trim();
        if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName) || firstName.Length > 100 || lastName.Length > 100 ||
            firstName.Any(char.IsControl) || lastName.Any(char.IsControl))
            throw new ArgumentException("Invalid person name.", nameof(request));
        return (firstName, lastName);
    }

    /// <summary>Requires the trusted identity and security stamp from the authenticated person.</summary>
    private static void ValidatePersonalProfileScope(string accountId, string stamp)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || string.IsNullOrWhiteSpace(stamp))
            throw new UnauthorizedAccessException();
    }
}
