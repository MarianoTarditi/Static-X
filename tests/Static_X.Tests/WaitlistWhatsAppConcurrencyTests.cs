using System.Net;
using BLL;
using BLL.DTOs.Classes;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Theory]
    [InlineData("start")]
    [InlineData("revoke")]
    [InlineData("read")]
    public async Task WhatsApp_StaleScopeCannotMutateOrReadConsentAndCannotBypassAuthorizationByState(string action)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, student);
        using var scope = Scope(app, out var db);
        var consent = await db.WaitlistWhatsAppConsents.SingleAsync();
        var digest = consent.ChallengeDigest;
        var service = new WaitlistWhatsAppService(new WaitlistWhatsAppRepository(db, app.Clock), app.Clock);
        var revision = consent.MembershipRevision;
        using (var otherScope = Scope(app, out var otherDb))
        {
            var membership = await otherDb.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "Student");
            membership.Revision = Guid.NewGuid();
            await otherDb.SaveChangesAsync();
        }
        Func<Task> operation = action switch
        {
            "start" => () => service.StartAsync(1, "Student", revision, new WaitlistWhatsAppStartRequest("+9990000000002", true), default),
            "revoke" => () => service.RevokeAsync(1, "Student", revision, default),
            _ => () => service.ReadAsync(1, "Student", revision, default)
        };
        await Assert.ThrowsAsync<UnauthorizedAccessException>(operation);
        using var finalScope = Scope(app, out var finalDb);
        var unchanged = await finalDb.WaitlistWhatsAppConsents.SingleAsync();
        Assert.Equal((digest, revision, (DateTimeOffset?)null), (unchanged.ChallengeDigest, unchanged.MembershipRevision, unchanged.VerifiedAt));
        Assert.False(await VerifyWhatsAppAsync(app, code));
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("reissue")]
    [InlineData("revoke")]
    public async Task WhatsApp_WaitingVerificationRechecksWinningConsumptionReplacementOrRevocationUnderMutex(string winner)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, student);
        var gate = new TransactionGate();
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddDbContext<StaticXDbContext>(options => options.AddInterceptors(gate))));
        using var delayedScope = factory.Services.CreateScope();
        var delayedDb = delayedScope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        // Prime the tracked row, then pause before the verification transaction acquires the gym mutex.
        await delayedDb.WaitlistWhatsAppConsents.SingleAsync();
        gate.Armed = true;
        var pending = new WaitlistWhatsAppVerifier(new WaitlistWhatsAppRepository(delayedDb, app.Clock))
            .VerifyAsync(1, new WaitlistWhatsAppInboundProof(SyntheticSender, code), default);
        string? replacement = null;
        try
        {
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            switch (winner)
            {
                case "verify": Assert.True(await VerifyWhatsAppAsync(app, code)); break;
                case "reissue": replacement = await StartWhatsAppAsync(app, student); break;
                case "revoke": await ExpectAsync(SendAsync(student, HttpMethod.Delete, ConsentPath), HttpStatusCode.NoContent); break;
            }
        }
        finally { gate.Release.TrySetResult(); }
        Assert.False(await pending.WaitAsync(TimeSpan.FromSeconds(10)));
        if (replacement is not null) Assert.True(await VerifyWhatsAppAsync(app, replacement));
        using var finalScope = Scope(app, out var finalDb);
        if (winner == "revoke") Assert.Empty(await finalDb.WaitlistWhatsAppConsents.ToArrayAsync());
        else Assert.NotNull((await finalDb.WaitlistWhatsAppConsents.SingleAsync()).VerifiedAt);
    }

    [Fact]
    public async Task WhatsApp_ReusedConsentScopeCannotReviveDeletedConsent()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, student);
        using var scope = Scope(app, out var db);
        var service = new WaitlistWhatsAppService(new WaitlistWhatsAppRepository(db, app.Clock), app.Clock);
        var revision = (await db.WaitlistWhatsAppConsents.SingleAsync()).MembershipRevision;
        Assert.True((await service.ReadAsync(1, "Student", revision, default)).IsPending);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, ConsentPath), HttpStatusCode.NoContent);
        var status = await service.ReadAsync(1, "Student", revision, default);
        Assert.False(status.IsPending);
        Assert.False(status.IsVerified);
        var replacement = await service.StartAsync(1, "Student", revision, new WaitlistWhatsAppStartRequest(SyntheticSender, true), default);
        Assert.False(await VerifyWhatsAppAsync(app, code));
        Assert.True(await VerifyWhatsAppAsync(app, replacement.Challenge));
    }

    [Theory]
    [InlineData("digest")]
    [InlineData("state")]
    [InlineData("revision")]
    [InlineData("foreign ficha")]
    [InlineData("foreign membership")]
    public async Task WhatsApp_RelationalChecksRejectInvalidStateAndForeignPrincipals(string invalid)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var code = await StartWhatsAppAsync(app, student);
        using var scope = Scope(app, out var db);
        Func<Task> write = invalid switch
        {
            "digest" => () => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE WaitlistWhatsAppConsents SET ChallengeDigest = {"short"}"),
            "state" => () => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE WaitlistWhatsAppConsents SET VerifiedAt = {app.Clock.Now}"),
            "revision" => () => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE WaitlistWhatsAppConsents SET MembershipRevision = {Guid.Empty}"),
            "foreign ficha" => () => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE WaitlistWhatsAppConsents SET StudentId = {2}"),
            _ => () => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE WaitlistWhatsAppConsents SET AccountId = {"unowned"}")
        };
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(write);
        Assert.True(await VerifyWhatsAppAsync(app, code));
    }
}
