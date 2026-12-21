using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using BLL.DTOs.Activations;

namespace BLL;

/// <summary>Validates a replacement email for a pending initial gym administrator.</summary>
public sealed partial class ActivationService
{
    /// <summary>Tells whether the provisioned gym's initial administrator was assigned directly, without an invitation.</summary>
    public Task<bool> IsAdministratorAssignedDirectlyAsync(int gymId, CancellationToken ct = default) =>
        gymId <= 0 ? Task.FromResult(false) : repository.IsAdministratorAssignedDirectlyAsync(gymId, ct);

    /// <summary>Validates the new email and asks persistence to replace it and queue a fresh protected invitation.</summary>
    public async Task<bool> ChangeAdministratorEmailAsync(int gymId, string accountId, ChangeAdministratorEmailRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var email = request.Email?.Trim();
        if (gymId <= 0 || string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || string.IsNullOrWhiteSpace(email) ||
            email.Length > 256 || !System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email)
            throw new ArgumentException("Invalid administrator email change.");
        RequireKeyRing();
        var id = Guid.NewGuid();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var protectedToken = protection.CreateProtector("Static-X.ActivationDelivery.v1", id.ToString("N")).Protect(token);
        var now = clock.GetUtcNow();
        try
        {
            return await repository.ChangeAdministratorEmailAsync(gymId, accountId, email, Hash(token), id, protectedToken,
                now, now.AddHours(24), ct);
        }
        catch (DAL.Repositories.Exceptions.EmailAlreadyRegisteredException) { throw new BLL.Exceptions.EmailAlreadyRegisteredException(); }
        catch (DAL.Repositories.Exceptions.InvitationAlreadyAcceptedException) { throw new BLL.Exceptions.InvitationAlreadyAcceptedException(); }
    }
}
