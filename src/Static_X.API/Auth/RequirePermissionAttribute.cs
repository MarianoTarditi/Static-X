using Entity;
using Microsoft.AspNetCore.Authorization;

namespace Static_X.API.Auth;

/// <summary>Declares the module and action an endpoint requires; it is checked on the server on every request, in addition to the role.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public const string PolicyPrefix = "permission:";

    public RequirePermissionAttribute(int module, int action)
    {
        Module = PermissionModule.FromValue(module);
        Action = PermissionAction.FromValue(action);
        Policy = $"{PolicyPrefix}{module}:{action}";
    }

    public PermissionModule Module { get; }
    public PermissionAction Action { get; }
}

/// <summary>Numeric module values for attribute arguments, mirroring the PermissionModule catalog.</summary>
public static class Modules
{
    public const int Students = 1;
    public const int Payments = 2;
    public const int Reception = 3;
    public const int Routines = 4;
    public const int Invitations = 5;
    public const int Audit = 6;
}

/// <summary>Numeric action values for attribute arguments, mirroring the PermissionAction catalog.</summary>
public static class Actions
{
    public const int View = 1;
    public const int Create = 2;
    public const int Update = 3;
    public const int Delete = 4;
}
