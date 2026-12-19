using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads and updates the authenticated person's display name and person names.</summary>
public sealed partial class AccountRepository
{
    /// <summary>Reads the display name using the current person stamp.</summary>
    public async Task<(bool Found, string? DisplayName)> ReadDisplayNameAsync(string accountId, string stamp, CancellationToken ct)
    {
        var row = await PersonalProfile(accountId, stamp).Select(person => new { person.DisplayName }).SingleOrDefaultAsync(ct);
        return (row is not null, row?.DisplayName);
    }

    /// <summary>Reads the display name and person names using the current person stamp.</summary>
    public async Task<(bool Found, string? DisplayName, string FirstName, string LastName)> ReadPersonalProfileAsync(string accountId,
        string stamp, CancellationToken ct)
    {
        var row = await PersonalProfile(accountId, stamp)
            .Select(person => new { person.DisplayName, person.FirstName, person.LastName }).SingleOrDefaultAsync(ct);
        return row is null ? (false, null, string.Empty, string.Empty) : (true, row.DisplayName, row.FirstName, row.LastName);
    }

    /// <summary>Writes only the display name and the optimistic concurrency marker.</summary>
    public async Task<bool> WriteDisplayNameAsync(string accountId, string stamp, string? displayName, CancellationToken ct)
    {
        var concurrencyStamp = Guid.NewGuid().ToString();
        return await PersonalProfile(accountId, stamp).ExecuteUpdateAsync(setters => setters
            .SetProperty(person => person.DisplayName, displayName)
            .SetProperty(person => person.ConcurrencyStamp, concurrencyStamp), ct) == 1;
    }

    /// <summary>Writes only the person's first and last name and the optimistic concurrency marker.</summary>
    public async Task<bool> WritePersonalNameAsync(string accountId, string stamp, string firstName, string lastName, CancellationToken ct)
    {
        var concurrencyStamp = Guid.NewGuid().ToString();
        return await PersonalProfile(accountId, stamp).ExecuteUpdateAsync(setters => setters
            .SetProperty(person => person.FirstName, firstName)
            .SetProperty(person => person.LastName, lastName)
            .SetProperty(person => person.ConcurrencyStamp, concurrencyStamp), ct) == 1;
    }

    /// <summary>Sets a same-gym Trainer's names under the tenant mutex only when the person has no membership or authority elsewhere.</summary>
    public async Task<PersonNameUpdateStatus> SetTrainerNameAsync(int gymId, string accountId, string firstName, string lastName,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450)
            throw new ArgumentException("Invalid account identifier.", nameof(accountId));
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return PersonNameUpdateStatus.NotFound;
        var isTrainer = await context.GymMemberships.AsNoTracking().AnyAsync(m =>
            m.AccountId == accountId && m.GymId == gymId && m.Role == AccountRole.Trainer, cancellationToken);
        if (!isTrainer) return PersonNameUpdateStatus.NotFound;
        var shared = await context.GymMemberships.AsNoTracking().AnyAsync(m => m.AccountId == accountId && m.GymId != gymId, cancellationToken) ||
            await context.Users.AsNoTracking().AnyAsync(u => u.Id == accountId && u.IsPlatformAdministrator, cancellationToken);
        if (shared) return PersonNameUpdateStatus.SharedPerson;
        var concurrencyStamp = Guid.NewGuid().ToString();
        var updated = await context.Users.Where(u => u.Id == accountId).ExecuteUpdateAsync(setters => setters
            .SetProperty(u => u.FirstName, firstName)
            .SetProperty(u => u.LastName, lastName)
            .SetProperty(u => u.ConcurrencyStamp, concurrencyStamp), cancellationToken);
        if (updated != 1) return PersonNameUpdateStatus.NotFound;
        await transaction.CommitAsync(cancellationToken);
        return PersonNameUpdateStatus.Updated;
    }

    /// <summary>Scopes profile operations to the live person independently of gym membership.</summary>
    private IQueryable<IdentityAccount> PersonalProfile(string accountId, string stamp) => context.Users.Where(person =>
        person.Id == accountId && person.SecurityStamp == stamp && person.IsEnabled && person.EmailConfirmed && person.PasswordHash != null);
}
