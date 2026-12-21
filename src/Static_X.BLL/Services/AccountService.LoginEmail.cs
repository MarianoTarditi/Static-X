using System.Security.Cryptography;
using System.Text.Json;
using BLL.DTOs.Accounts;
using BLL.Interfaces;
using Entity;
using Microsoft.AspNetCore.DataProtection;

namespace BLL;

/// <summary>Coordinates verified sign-in email changes for the authenticated person.</summary>
public sealed partial class AccountService
{
    private readonly ILoginEmailChangeSender? loginEmailChangeSender;

    /// <summary>Requires the current password and delivers verification to the proposed address.</summary>
    public async Task<LoginEmailChangeStatus> RequestLoginEmailChangeAsync(string id, string stamp, RequestLoginEmailChange request, CancellationToken ct)
    {
        ValidatePersonalProfileScope(id, stamp);
        var email = request?.NewEmail?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > 256 || request?.CurrentPassword is not { Length: >= 1 and <= 1024 } password ||
            !System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email)
            return LoginEmailChangeStatus.Invalid;
        var ring = configuration["Activation:KeyRingPath"];
        if (loginEmailChangeSender is null || string.IsNullOrWhiteSpace(ring) || !Path.IsPathFullyQualified(ring) || !Directory.Exists(ring))
            return LoginEmailChangeStatus.DeliveryUnavailable;

        var profile = await repository.ReadPersonalProfileAsync(id, stamp, ct);
        var recipientName = profile.Found && (profile.FirstName + " " + profile.LastName).Trim() is { Length: > 0 } fullName ? fullName : null;
        var now = clock.GetUtcNow();
        var (status, token) = await repository.PrepareLoginEmailChangeAsync(id, stamp, email, password, now, ct);
        if (status != LoginEmailChangeStatus.Success || token is null) return status;
        var code = EmailChangeProtector(id, stamp).Protect(JsonSerializer.Serialize(new[] { email, token }), now.AddMinutes(30));
        return await loginEmailChangeSender.SendAsync(email, code, recipientName, ct) ? LoginEmailChangeStatus.Success : LoginEmailChangeStatus.DeliveryUnavailable;
    }

    /// <summary>Confirms an unexpired code bound to the signed-in account and its current stamp.</summary>
    public async Task<LoginEmailChangeStatus> ConfirmLoginEmailChangeAsync(string id, string stamp, ConfirmLoginEmailChange request, CancellationToken ct)
    {
        ValidatePersonalProfileScope(id, stamp);
        if (request?.Code?.Trim() is not { Length: >= 1 and <= 4096 } code) return LoginEmailChangeStatus.Invalid;
        string[]? values;
        DateTimeOffset expiration;
        try { values = JsonSerializer.Deserialize<string[]>(EmailChangeProtector(id, stamp).Unprotect(code, out expiration)); }
        catch (Exception error) when (error is CryptographicException or JsonException) { return LoginEmailChangeStatus.Invalid; }
        var now = clock.GetUtcNow();
        if (expiration <= now || values is not { Length: 2 }) return LoginEmailChangeStatus.Invalid;
        return await repository.ConfirmLoginEmailChangeAsync(id, stamp, values[0], values[1], now, ct);
    }

    /// <summary>Isolates email verification from recovery, invitation and session tokens.</summary>
    private ITimeLimitedDataProtector EmailChangeProtector(string id, string stamp) =>
        protection.CreateProtector("Static-X.LoginEmailChange.v1", id, stamp).ToTimeLimitedDataProtector();
}
