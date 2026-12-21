using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BLL;

/// <summary>Creates nonreversible, gym-bound lookup values from normalized DNI input.</summary>
public sealed class StudentDniLookup
{
    private readonly byte[]? key;

    /// <summary>Accepts a stable, externally configured 32-byte key.</summary>
    public StudentDniLookup(string? base64Key)
    {
        if (string.IsNullOrWhiteSpace(base64Key)) return;
        var buffer = new byte[32];
        if (!Convert.TryFromBase64String(base64Key, buffer, out var written) || written != buffer.Length)
            throw new InvalidOperationException("StudentDni:LookupKey must be a base64-encoded 32-byte key.");
        key = buffer;
    }

    public bool IsConfigured => key is not null;

    /// <summary>Computes the lookup for a required DNI, rejecting missing or malformed input and an unconfigured key.</summary>
    public string Require(int gymId, string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) throw new BLL.Exceptions.StudentDniRejectedException(missing: true);
        if (!IsConfigured) throw new BLL.Exceptions.StudentDniUnavailableException();
        return Compute(gymId, input) ?? throw new BLL.Exceptions.StudentDniRejectedException(missing: false);
    }

    /// <summary>Accepts plain digits or standard dotted thousands groups.</summary>
    public string? Compute(int gymId, string? input)
    {
        if (key is null || input is null || input.Length > 24) return null;
        var value = input.Trim();
        if (!Regex.IsMatch(value, @"\A(?:[0-9]{7,8}|[0-9]{1,2}\.[0-9]{3}\.[0-9]{3})\z")) return null;
        return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(
            $"Static-X.StudentDni.v1:{gymId.ToString(CultureInfo.InvariantCulture)}:{value.Replace(".", "", StringComparison.Ordinal)}")));
    }
}
