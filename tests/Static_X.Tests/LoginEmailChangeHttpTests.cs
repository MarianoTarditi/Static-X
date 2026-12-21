using System.Net;
using BLL.DTOs.Activations;
using BLL.Interfaces;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task LoginEmailChange_VerifiesNewAddressAndPreservesLiveInvitations()
    {
        var sender = new LoginEmailChangeCapture();
        await using var app = await TestApp.CreateAsync(activation: true, loginEmailChangeSender: sender);
        var home = await app.CreateGymAsync();
        var invitingGym = await app.CreateGymAsync();
        const string oldEmail = "original@example.invalid";
        const string newEmail = "replacement@example.invalid";
        const string password = "CorrectPassword1!";
        var account = await app.CreateAccountAsync(home, oldEmail, password, true, AccountRole.Trainer);
        await app.CreateAccountAsync(invitingGym, "inviter@example.invalid", password, true, AccountRole.GymAdmin);

        using var person = app.Client();
        using var otherSession = app.Client();
        using var inviter = app.Client();
        using var signedIn = await app.LoginAsync(person, home, oldEmail, password);
        using var secondLogin = await app.LoginAsync(otherSession, home, oldEmail, password);
        using var adminLogin = await app.LoginAsync(inviter, invitingGym, "inviter@example.invalid", password);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        const string requestPath = "/api/account/login-email/request";
        const string confirmPath = "/api/account/login-email/confirm";
        using var wrongPassword = await app.PostAsync(person, requestPath, new { newEmail, currentPassword = "WrongPassword1!" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        Assert.Null(sender.Code);
        using var requested = await app.PostAsync(person, requestPath, new { newEmail, currentPassword = password });
        Assert.Equal(HttpStatusCode.NoContent, requested.StatusCode);
        Assert.Equal(newEmail, sender.Recipient);
        Assert.Null(sender.RecipientName);
        Assert.NotNull(sender.Code);
        var code = sender.Code;
        using var wrongOwner = await app.PostAsync(inviter, confirmPath, new { code });
        Assert.Equal(HttpStatusCode.BadRequest, wrongOwner.StatusCode);
        using var oldBeforeConfirmation = await app.LoginAsync(otherSession, home, oldEmail, password);
        Assert.Equal(HttpStatusCode.OK, oldBeforeConfirmation.StatusCode);

        using var invited = await app.PostAsync(inviter, "/api/accounts/invitations",
            TestInvites.Request("email-change-boundary", oldEmail, AccountRole.Trainer, null));
        Assert.Equal(HttpStatusCode.OK, invited.StatusCode);
        using var blocked = await app.PostAsync(person, confirmPath, new { code });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        using var blockedRequest = await app.PostAsync(person, requestPath, new { newEmail, currentPassword = password });
        Assert.Equal(HttpStatusCode.Conflict, blockedRequest.StatusCode);
        Assert.Equal(1, sender.Deliveries);

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.ActivationInvitations.Where(row => row.AccountId == account.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        using var confirmed = await app.PostAsync(person, confirmPath, new { code });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using var stale = await otherSession.GetAsync("/api/account/me");
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
        using var oldLogin = await app.LoginAsync(person, home, oldEmail, password);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        using var updatedLogin = await app.LoginAsync(person, home, newEmail, password);
        Assert.Equal(HttpStatusCode.OK, updatedLogin.StatusCode);
        using var replay = await app.PostAsync(person, confirmPath, new { code });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal(2, await db.GymMemberships.CountAsync(row => row.AccountId == account.Id));
    }

    private sealed class LoginEmailChangeCapture : ILoginEmailChangeSender
    {
        public string? Recipient { get; private set; }
        public string? Code { get; private set; }
        public int Deliveries { get; private set; }

        public string? RecipientName { get; private set; }

        public Task<bool> SendAsync(string recipient, string code, string? recipientName, CancellationToken ct)
        {
            RecipientName = recipientName;
            Recipient = recipient;
            Code = code;
            Deliveries++;
            return Task.FromResult(true);
        }
    }
}
