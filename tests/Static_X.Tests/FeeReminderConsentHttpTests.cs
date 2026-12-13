using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Payments;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task FeeReminderConsent_StudentCanGrantAndRevokeWithoutCoverageWithCsrf()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        const string route = "/api/student/me/fee-reminder-consent";
        using var denied = await admin.GetAsync(route);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var original = (await student.GetFromJsonAsync<FeeReminderConsentResponse>(route))!;
        Assert.False(original.Authorized);
        using var withoutCsrf = await SendAsync(student, HttpMethod.Put, route, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);
        using var granted = await SendAsync(student, HttpMethod.Put, route + "?gymId=2&studentId=2");
        granted.EnsureSuccessStatusCode();
        var consent = (await granted.Content.ReadFromJsonAsync<FeeReminderConsentResponse>())!;
        Assert.Equal(app.Clock.Now, consent.GrantedAt);
        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        using var repeated = await SendAsync(student, HttpMethod.Put, route);
        repeated.EnsureSuccessStatusCode();
        Assert.Equal(consent.GrantedAt, (await repeated.Content.ReadFromJsonAsync<FeeReminderConsentResponse>())!.GrantedAt);
        using var scope = Scope(app, out var db);
        Assert.Empty(db.Payments);
        Assert.Empty(db.WaitlistWhatsAppConsents);
        Assert.Equal(1, Assert.Single(db.Set<FeeReminderConsent>()).GymId);
        using var revoked = await SendAsync(student, HttpMethod.Delete, route);
        revoked.EnsureSuccessStatusCode();
        Assert.True(revoked.Headers.CacheControl?.NoStore);
        Assert.False((await student.GetFromJsonAsync<FeeReminderConsentResponse>(route))!.Authorized);
    }
}
