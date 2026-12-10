using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using BLL;
using BLL.DTOs.Classes;
using DAL.Repositories.Implementation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string ConsentPath = "/api/student/me/waitlist-whatsapp";
    private const string SyntheticSender = "+9990000000001";

    private static async Task GrantWhatsAppAsync(PaymentHttpApp app, string actor)
    {
        using var scope = Scope(app, out var db);
        var revision = await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == actor).Select(m => m.Revision).SingleAsync();
        var service = new WaitlistWhatsAppService(new WaitlistWhatsAppRepository(db, app.Clock), app.Clock);
        var challenge = await service.StartAsync(1, actor, revision, new WaitlistWhatsAppStartRequest(SyntheticSender, true), default);
        Assert.True(await new WaitlistWhatsAppVerifier(new WaitlistWhatsAppRepository(db, app.Clock))
            .VerifyAsync(1, new WaitlistWhatsAppInboundProof(SyntheticSender, challenge.Challenge), default));
    }

    private static async Task<bool> VerifyWhatsAppAsync(PaymentHttpApp app, string code, string sender = SyntheticSender, int gymId = 1)
    {
        using var scope = Scope(app, out var db);
        return await new WaitlistWhatsAppVerifier(new WaitlistWhatsAppRepository(db, app.Clock))
            .VerifyAsync(gymId, new WaitlistWhatsAppInboundProof(sender, code), default);
    }

    private static async Task<string> StartWhatsAppAsync(PaymentHttpApp app, HttpClient student, string sender = SyntheticSender)
    {
        using var response = await app.PostAsync(student, ConsentPath, new { phone = sender, authorize = true });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(app.Clock.Now.AddMinutes(10), payload.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.False(payload.TryGetProperty("phone", out _));
        return payload.GetProperty("challenge").GetString()!;
    }

    [Fact]
    public async Task WhatsApp_OwnStatusDoesNotRequireCoverageAndStartsUnauthorized()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using var response = await student.GetAsync(ConsentPath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var status = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(status.GetProperty("isVerified").GetBoolean());
        Assert.False(status.GetProperty("isPending").GetBoolean());
        Assert.False(status.TryGetProperty("phone", out _));
    }

    [Fact]
    public async Task WhatsApp_HttpRequiresSignedInSelectedStudentAndCsrfWithoutMutatingConsent()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var owner = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, owner);
        using var anonymous = Client(app.Factory);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using (var scope = Scope(app, out var db))
        {
            db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "Student", Role = AccountRole.Student, IsEnabled = true, IsAccepted = true });
            await db.SaveChangesAsync();
        }
        using var unselected = await app.LoginAsync(AccountRole.Student);
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Delete })
        {
            var body = method == HttpMethod.Post ? new { phone = SyntheticSender, authorize = true } : null;
            using var missing = await SendAsync(anonymous, method, ConsentPath, body, csrf: false);
            Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
            foreach (var client in new[] { admin, trainer, platform, unselected })
            {
                using var denied = await SendAsync(client, method, ConsentPath, body);
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            }
            if (method != HttpMethod.Get)
            {
                using var noCsrf = await SendAsync(owner, method, ConsentPath, body, csrf: false);
                Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
                Assert.True(noCsrf.Headers.CacheControl?.NoStore);
            }
        }
        Assert.True(await VerifyWhatsAppAsync(app, code));
        using var finalScope = Scope(app, out var finalDb);
        Assert.Single(await finalDb.WaitlistWhatsAppConsents.ToArrayAsync());
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("9990000000001", true)]
    [InlineData("+0999000000001", true)]
    [InlineData("+999 0000000001", true)]
    [InlineData("+99900000000010000", true)]
    [InlineData(SyntheticSender, false)]
    public async Task WhatsApp_InvalidOrNonExplicitConsentNeverPersists(string phone, bool authorize)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using var response = await app.PostAsync(student, ConsentPath, new { phone, authorize });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = Scope(app, out var db);
        Assert.Empty(await db.WaitlistWhatsAppConsents.ToArrayAsync());
        var revision = (await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "Student")).Revision;
        var service = new WaitlistWhatsAppService(new WaitlistWhatsAppRepository(db, app.Clock), app.Clock);
        await Assert.ThrowsAsync<ArgumentException>(() => service.StartAsync(1, "Student", revision, new WaitlistWhatsAppStartRequest(phone, authorize), default));
        Assert.Empty(await db.WaitlistWhatsAppConsents.ToArrayAsync());
    }

    [Fact]
    public async Task WhatsApp_ChallengeRequiresExactAuthenticatedSenderAndTrustedRecipientGymAndIsOneUse()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var owner = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, owner);
        Assert.Equal(64, code.Length);
        Assert.False(await VerifyWhatsAppAsync(app, code, "+9990000000002"));
        Assert.False(await VerifyWhatsAppAsync(app, code, gymId: 2));
        Assert.False(await VerifyWhatsAppAsync(app, "malformed"));
        using (var scope = Scope(app, out var db))
        {
            var consent = await db.WaitlistWhatsAppConsents.SingleAsync();
            Assert.Equal(64, consent.ChallengeDigest!.Length);
            Assert.NotEqual(code, consent.ChallengeDigest);
            Assert.Equal(64, consent.SenderDigest.Length);
            Assert.DoesNotContain(SyntheticSender, consent.SenderDigest);
            Assert.Null(consent.VerifiedAt);
        }
        Assert.True(await VerifyWhatsAppAsync(app, code));
        Assert.False(await VerifyWhatsAppAsync(app, code));
        using var status = await owner.GetAsync(ConsentPath);
        var payload = await status.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(payload.GetProperty("isVerified").GetBoolean());
        Assert.False(payload.GetProperty("isPending").GetBoolean());
        using var finalScope = Scope(app, out var finalDb);
        var verified = await finalDb.WaitlistWhatsAppConsents.SingleAsync();
        Assert.Null(verified.ChallengeDigest);
        Assert.Null(verified.ExpiresAt);
        Assert.Equal(app.Clock.Now, verified.VerifiedAt);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task WhatsApp_ChallengeExpiryIsStrictAndCheckedAtVerification(long ticksFromExpiry, bool accepted)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, student);
        app.Clock.Now = app.Clock.Now.AddMinutes(10).AddTicks(ticksFromExpiry);
        Assert.Equal(accepted, await VerifyWhatsAppAsync(app, code));
        using var scope = Scope(app, out var db);
        Assert.Equal(accepted, (await db.WaitlistWhatsAppConsents.SingleAsync()).VerifiedAt is not null);
    }

    [Fact]
    public async Task WhatsApp_ReissueAndChangedNumberInvalidateOldCodesAndRequireNewAuthorization()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var first = await StartWhatsAppAsync(app, student);
        var second = await StartWhatsAppAsync(app, student);
        Assert.NotEqual(first, second);
        Assert.False(await VerifyWhatsAppAsync(app, first));
        Assert.True(await VerifyWhatsAppAsync(app, second));
        var changed = await StartWhatsAppAsync(app, student, "+9990000000002");
        using (var scope = Scope(app, out var db)) Assert.Null((await db.WaitlistWhatsAppConsents.SingleAsync()).VerifiedAt);
        Assert.False(await VerifyWhatsAppAsync(app, second));
        Assert.False(await VerifyWhatsAppAsync(app, changed));
        Assert.True(await VerifyWhatsAppAsync(app, changed, "+9990000000002"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatsApp_RevokeInvalidatesPendingAndVerifiedConsentWithoutCoverage(bool verify)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, student);
        if (verify) Assert.True(await VerifyWhatsAppAsync(app, code));
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, ConsentPath), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, ConsentPath), HttpStatusCode.NoContent);
        Assert.False(await VerifyWhatsAppAsync(app, code));
        using var scope = Scope(app, out var db);
        Assert.Empty(await db.WaitlistWhatsAppConsents.ToArrayAsync());
    }
}
