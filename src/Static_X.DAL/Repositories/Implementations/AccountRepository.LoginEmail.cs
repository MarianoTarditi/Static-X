using System.Data;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Verifies and changes the personal sign-in address without altering gym records.</summary>
public sealed partial class AccountRepository
{
    /// <summary>Validates the current credentials and generates proof for the proposed address.</summary>
    public async Task<(LoginEmailChangeStatus Status, string? Token)> PrepareLoginEmailChangeAsync(string id, string stamp,
        string email, string password, DateTimeOffset now, CancellationToken ct)
    {
        var person = await context.Users.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct);
        if (!MatchesEmailChangePerson(person, stamp) || await users.IsLockedOutAsync(person!) ||
            users.PasswordHasher.VerifyHashedPassword(person!, person!.PasswordHash!, password) == PasswordVerificationResult.Failed)
            return (LoginEmailChangeStatus.Invalid, null);

        var status = await CheckLoginEmailChangeAsync(person!, email, now, ct);
        return status == LoginEmailChangeStatus.Success
            ? (status, await users.GenerateChangeEmailTokenAsync(person!, email)) : (status, null);
    }

    /// <summary>Rechecks pending invitations and commits the verified email and rotated security stamp together.</summary>
    public async Task<LoginEmailChangeStatus> ConfirmLoginEmailChangeAsync(string id, string stamp, string email, string token,
        DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var person = await context.Users.SingleOrDefaultAsync(row => row.Id == id, ct);
        if (!MatchesEmailChangePerson(person, stamp)) return LoginEmailChangeStatus.Invalid;
        var status = await CheckLoginEmailChangeAsync(person!, email, now, ct);
        if (status != LoginEmailChangeStatus.Success) return status;

        ct.ThrowIfCancellationRequested();
        var updated = await users.ChangeEmailAsync(person!, email, token);
        if (!updated.Succeeded) return LoginEmailChangeStatus.Invalid;
        await transaction.CommitAsync(ct);
        return LoginEmailChangeStatus.Success;
    }

    /// <summary>Matches the live person's security stamp using exact comparison.</summary>
    private static bool MatchesEmailChangePerson(IdentityAccount? person, string stamp) => person is not null &&
        Eligible(person) && string.Equals(person.SecurityStamp, stamp, StringComparison.Ordinal);

    /// <summary>Rejects a reserved address or a live, unaccepted invitation for the current address.</summary>
    private async Task<LoginEmailChangeStatus> CheckLoginEmailChangeAsync(IdentityAccount person, string email, DateTimeOffset now, CancellationToken ct)
    {
        var utc = now.UtcDateTime;
        if (await context.ActivationInvitations.AnyAsync(invitation => invitation.AccountId == person.Id &&
            invitation.RequiresOwnershipAcceptance && invitation.ConsumedAt == null && invitation.RevokedAt == null && invitation.ExpiresAt > utc &&
            context.GymMemberships.Any(member => member.AccountId == person.Id && member.GymId == invitation.GymId &&
                member.Role == invitation.ExpectedRole && !member.IsAccepted && !member.IsBlocked && !member.StudentAccessSuspended), ct))
            return LoginEmailChangeStatus.PendingInvitation;

        var normalized = users.NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 256 ||
            await context.Users.AnyAsync(row => row.NormalizedEmail == normalized, ct)) return LoginEmailChangeStatus.UnavailableEmail;
        return LoginEmailChangeStatus.Success;
    }
}
