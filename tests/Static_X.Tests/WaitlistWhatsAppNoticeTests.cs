using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL;
using BLL.DTOs.Classes;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Theory]
    [InlineData("absent")]
    [InlineData("pending")]
    [InlineData("revoked")]
    [InlineData("number")]
    [InlineData("foreign gym")]
    [InlineData("foreign account")]
    [InlineData("foreign ficha")]
    [InlineData("revision")]
    [InlineData("blocked")]
    [InlineData("pending membership")]
    [InlineData("role")]
    [InlineData("suspension")]
    [InlineData("unlinked")]
    [InlineData("inactive")]
    public async Task WhatsApp_QueuedNoticeCannotUseUnverifiedRevokedOrForeignAuthorization(string change)
    {
        await using var app = await NoticeFixtureAsync(grantConsent: change is not ("absent" or "pending"));
        await ChangeWhatsAppAuthorizationAsync(app, change);
        var fake = new NoticeFake();
        Assert.Equal(1, await ProcessNoticesAsync(app, fake));
        Assert.Equal(0, fake.Calls);
        using var scope = Scope(app, out var db);
        Assert.Equal(ClassWaitlistNoticeState.Suppressed, (await db.ClassWaitlistNotices.SingleAsync()).State);
        Assert.Null((await db.ClassWaitlistHolds.SingleAsync()).ClosedAt);
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("number")]
    [InlineData("foreign gym")]
    [InlineData("foreign account")]
    [InlineData("foreign ficha")]
    [InlineData("revision")]
    [InlineData("blocked")]
    [InlineData("pending membership")]
    [InlineData("role")]
    [InlineData("suspension")]
    [InlineData("unlinked")]
    [InlineData("inactive")]
    public async Task WhatsApp_FinalPretransportGuardRechecksFreshConsentAfterClaim(string change)
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        // Keep the repository/context alive across the concurrent change to reject stale tracked facts too.
        var repository = new ClassScheduleRepository(db, app.Clock);
        var claim = Assert.IsType<ClassWaitlistNoticeClaim>(await repository.ClaimWaitlistNoticeAsync(1, default));
        Assert.NotEqual(Guid.Empty, claim.LeaseId);
        await ChangeWhatsAppAuthorizationAsync(app, change);
        Assert.False(await repository.RecheckWaitlistNoticeAsync(claim, default));
        var fake = new NoticeFake();
        Assert.Equal(0, await ProcessNoticesAsync(app, fake));
        Assert.Equal(0, fake.Calls);
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(ClassWaitlistNoticeState.Suppressed, (await finalDb.ClassWaitlistNotices.SingleAsync()).State);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Fact]
    public async Task WhatsApp_VerifiedGrantAllowsNoticeButNeverConfirmsReservationOrHoldsMutexDuringTransport()
    {
        await using var app = await NoticeFixtureAsync();
        var fake = new NoticeFake(async (_, _) =>
        {
            using var scope = Scope(app, out var db);
            Assert.Null(db.Database.CurrentTransaction);
            var revision = (await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "SecondStudent")).Revision;
            await new WaitlistWhatsAppService(new WaitlistWhatsAppRepository(db, app.Clock), app.Clock)
                .RevokeAsync(1, "SecondStudent", revision, default);
        });
        Assert.Equal(1, await ProcessNoticesAsync(app, fake));
        Assert.Equal(1, fake.Calls);
        using var finalScope = Scope(app, out var finalDb);
        // Revocation after transport starts cannot undo that invocation; completion still observes revocation.
        Assert.Equal(ClassWaitlistNoticeState.Suppressed, (await finalDb.ClassWaitlistNotices.SingleAsync()).State);
        Assert.Null((await finalDb.ClassWaitlistHolds.SingleAsync()).ClosedAt);
        Assert.Null((await finalDb.ClassWaitlistEntries.SingleAsync()).ClosedAt);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    private static async Task ChangeWhatsAppAuthorizationAsync(PaymentHttpApp app, string change)
    {
        using var scope = Scope(app, out var db);
        var membership = await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "SecondStudent");
        var service = new WaitlistWhatsAppService(new WaitlistWhatsAppRepository(db, app.Clock), app.Clock);
        if (change == "absent") return;
        if (change == "revoked") { await service.RevokeAsync(1, "SecondStudent", membership.Revision, default); return; }
        if (change is "pending" or "number")
        {
            await service.StartAsync(1, "SecondStudent", membership.Revision, new WaitlistWhatsAppStartRequest("+9990000000002", true), default);
            return;
        }
        var consent = await db.WaitlistWhatsAppConsents.SingleAsync();
        switch (change)
        {
            case "foreign gym":
                db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "SecondStudent", Role = AccountRole.Student, IsAccepted = true, IsEnabled = true, Revision = membership.Revision });
                db.Alumnos.Add(new Student { Id = 40, GymId = 2, AccountId = "SecondStudent", FirstName = "Synthetic", LastName = "Foreign", Email = "foreign@example.invalid" });
                db.WaitlistWhatsAppConsents.Remove(consent);
                db.WaitlistWhatsAppConsents.Add(new WaitlistWhatsAppConsent { GymId = 2, AccountId = consent.AccountId, StudentId = 40,
                    MembershipRevision = consent.MembershipRevision, SenderDigest = consent.SenderDigest, VerifiedAt = app.Clock.Now });
                break;
            case "foreign account":
                // A valid grant belonging to another linked Student is not authorization for the actual offer owner.
                db.WaitlistWhatsAppConsents.Remove(consent);
                var own = await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "Student");
                db.WaitlistWhatsAppConsents.Add(new WaitlistWhatsAppConsent { GymId = 1, AccountId = "Student", StudentId = 1,
                    MembershipRevision = own.Revision, SenderDigest = consent.SenderDigest, VerifiedAt = app.Clock.Now });
                break;
            case "foreign ficha": consent.StudentId = 1; break;
            case "revision": membership.Revision = Guid.NewGuid(); break;
            case "blocked": membership.IsBlocked = true; membership.IsEnabled = false; break;
            case "pending membership": membership.IsAccepted = false; break;
            case "role": membership.Role = AccountRole.Trainer; break;
            case "suspension": membership.StudentAccessSuspended = true; membership.IsEnabled = false; break;
            case "unlinked": (await db.Alumnos.SingleAsync(s => s.Id == 3)).AccountId = null; break;
            case "inactive": (await db.Alumnos.SingleAsync(s => s.Id == 3)).IsActive = false; break;
            default: throw new ArgumentException("Unknown test change.", nameof(change));
        }
        await db.SaveChangesAsync();
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("blocked")]
    [InlineData("role")]
    [InlineData("unlinked")]
    [InlineData("inactive")]
    public async Task WhatsApp_InboundProofCannotAdmitStaleMembershipOrChangedFicha(string change)
    {
        await using var app = await NoticeFixtureAsync(false);
        using var student = Client(app.Factory);
        using var login = await app.PostAsync(student, "/api/account/login", new { email = "secondstudent@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var code = await StartWhatsAppAsync(app, student);
        using (var scope = Scope(app, out var db))
        {
            var membership = await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "SecondStudent");
            var ficha = await db.Alumnos.SingleAsync(s => s.Id == 3);
            switch (change)
            {
                case "revision": membership.Revision = Guid.NewGuid(); break;
                case "blocked": membership.IsBlocked = true; membership.IsEnabled = false; break;
                case "role": membership.Role = AccountRole.Trainer; break;
                case "unlinked": ficha.AccountId = null; break;
                case "inactive": ficha.IsActive = false; break;
            }
            await db.SaveChangesAsync();
        }
        Assert.False(await VerifyWhatsAppAsync(app, code));
        using var finalScope = Scope(app, out var finalDb);
        Assert.Null((await finalDb.WaitlistWhatsAppConsents.SingleAsync()).VerifiedAt);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Fact]
    public async Task WhatsApp_SelectedGymCannotSeeRevokeOrVerifyAnotherGymConsentOrAdoptFichaPhone()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using (var scope = Scope(app, out var db))
        {
            db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "Student", Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
            db.Alumnos.Add(new Student { Id = 40, GymId = 2, AccountId = "Student", FirstName = "Synthetic", LastName = "Other", Email = "other@example.invalid" });
            await db.SaveChangesAsync();
        }
        using var student = await app.LoginAsync(AccountRole.Student);
        using var selected = await app.PostAsync(student, "/api/account/memberships/select", new { gymId = 1 });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        var code = await StartWhatsAppAsync(app, student);
        using var switched = await app.PostAsync(student, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        using var status = await student.GetAsync(ConsentPath + "?gymId=1&accountId=Student&studentId=1");
        var payload = await status.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(payload.GetProperty("isPending").GetBoolean());
        Assert.False(payload.GetProperty("isVerified").GetBoolean());
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, ConsentPath + "?gymId=1"), HttpStatusCode.NoContent);
        Assert.False(await VerifyWhatsAppAsync(app, code, gymId: 2));
        Assert.True(await VerifyWhatsAppAsync(app, code));
        using var finalScope = Scope(app, out var finalDb);
        var consent = Assert.Single(await finalDb.WaitlistWhatsAppConsents.ToArrayAsync());
        Assert.Equal((1, "Student", 1), (consent.GymId, consent.AccountId, consent.StudentId));
    }
}
