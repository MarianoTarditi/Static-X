using System.Security.Cryptography;
using System.Text.Json;
using BLL.DTOs.Reception;
using BLL.Services.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace Static_X.API.Auth;

/// <summary>Authenticates and encrypts reception pass bindings with the existing application key ring.</summary>
public sealed class ReceptionPassProtector : IReceptionPassProtector
{
    private readonly IDataProtector protector;

    public ReceptionPassProtector(IDataProtectionProvider provider)
    {
        protector = provider.CreateProtector("Static-X.Reception.QrPass.v1");
    }

    public string Protect(ReceptionPassPayload payload) =>
        WebEncoders.Base64UrlEncode(protector.Protect(JsonSerializer.SerializeToUtf8Bytes(payload)));

    public ReceptionPassPayload? Unprotect(string? pass)
    {
        if (pass is null or { Length: < 32 or > 8192 }) return null;
        try
        {
            var bytes = WebEncoders.Base64UrlDecode(pass);
            if (!string.Equals(pass, WebEncoders.Base64UrlEncode(bytes), StringComparison.Ordinal)) return null;
            return JsonSerializer.Deserialize<ReceptionPassPayload>(protector.Unprotect(bytes));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException)
        {
            return null;
        }
    }
}
