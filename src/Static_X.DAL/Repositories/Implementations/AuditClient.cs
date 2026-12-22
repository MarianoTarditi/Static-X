using Microsoft.AspNetCore.Http;

namespace DAL.Repositories.Implementation;

/// <summary>Reads where an audited request came from: the client IP address and the raw User-Agent, both bounded for storage.</summary>
internal static class AuditClient
{
    /// <summary>Maximum stored User-Agent length.</summary>
    private const int UserAgentLength = 512;

    /// <summary>Returns the client IP address and User-Agent of the request, or nulls outside an HTTP request.</summary>
    public static (string? IpAddress, string? UserAgent) From(HttpContext? http)
    {
        if (http is null) return (null, null);
        var ip = http.Connection.RemoteIpAddress;
        if (ip is { IsIPv4MappedToIPv6: true }) ip = ip.MapToIPv4();
        var agent = http.Request.Headers.UserAgent.ToString();
        return (ip?.ToString(), string.IsNullOrWhiteSpace(agent) ? null : agent.Length > UserAgentLength ? agent[..UserAgentLength] : agent);
    }

    /// <summary>Freezes a person's display name: full name when present, email otherwise.</summary>
    public static string DisplayName(string? firstName, string? lastName, string? email)
    {
        var name = $"{firstName} {lastName}".Trim();
        var value = name.Length > 0 ? name : email ?? string.Empty;
        return value.Length > 256 ? value[..256] : value;
    }
}
