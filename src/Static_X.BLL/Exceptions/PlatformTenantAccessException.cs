namespace BLL.Exceptions;

/// <summary>Signals that a platform administrator attempted to enter, join or be invited to a gym.</summary>
public sealed class PlatformTenantAccessException : InvalidOperationException
{
    /// <summary>Represents the refusal without exposing account details.</summary>
    public PlatformTenantAccessException() : base("Platform administrators cannot operate inside a gym.")
    {
    }
}
