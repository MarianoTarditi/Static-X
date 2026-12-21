using BLL.DTOs.Activations;
using Entity;

namespace Static_X.Tests;

/// <summary>Builds invitation requests with the names that Trainer invitations require.</summary>
internal static class TestInvites
{
    /// <summary>Creates a request, adding a default first and last name for Trainer invitations.</summary>
    public static InviteAccountRequest Request(string key, string email, AccountRole role, int? studentId = null) =>
        role == AccountRole.Trainer
            ? new InviteAccountRequest(key, email, role, studentId, "Test", "Trainer")
            : new InviteAccountRequest(key, email, role, studentId);
}
