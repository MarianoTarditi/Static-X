using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Activations;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class StudentHttpTests
{
    private const string RosterPath = "/api/students/roster";
    private static readonly DateTimeOffset RosterNow = new(2026, 11, 16, 2, 59, 59, TimeSpan.Zero);
    private static readonly DateOnly RosterToday = new(2026, 11, 15);

    [Theory]
    [InlineData(AccountRole.GymAdmin)]
    public async Task StudentRoster_NameOnlyPagingAndStateFiltersAreTenantScoped(AccountRole role)
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        var other = await app.GymAsync();
        using var client = await app.LoginAsync(gym, role);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var first = RosterFicha(db, gym, "Ana%_", "Smith");
        var second = RosterFicha(db, gym, "Ana%_", "Smith", active: false);
        var third = RosterFicha(db, gym, "AnaXY", "Smith");
        var emailOnly = RosterFicha(db, gym, "Jo", "Jones", email: "MATCH-ONLY@EXAMPLE.INVALID");
        RosterFicha(db, other, "Ana%_", "Smith");
        await db.SaveChangesAsync();

        var page = await ReadRosterAsync(client, $"?gymId={other}&search=%20na%25_%20SmI%20&pageSize=1&page=2&paymentStatus=NoPayments&appAccessState=NoAccount");
        Assert.Equal(new[] { "businessDate", "items", "page", "pageSize", "totalCount" }, page.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("2026-11-15", page.GetProperty("businessDate").GetString());
        Assert.Equal(2, page.GetProperty("page").GetInt32());
        Assert.Equal(1, page.GetProperty("pageSize").GetInt32());
        Assert.Equal(2, page.GetProperty("totalCount").GetInt32());
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(new[] { "accessActivatedAt", "accessRestorable", "accountLinked", "activo", "apellido", "appAccessState", "email", "hasDni", "hasRoutine", "id", "lastInvitedAt", "lastPaidOn", "lastPaymentMethod", "nombre", "paidThrough", "paymentStatus", "registered", "registeredOn", "trainerAccountId", "trainerName" }, row.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(second.Id, row.GetProperty("id").GetInt32());
        Assert.False(row.GetProperty("activo").GetBoolean());
        Assert.Equal("Ana%_", row.GetProperty("nombre").GetString());
        Assert.Equal("Smith", row.GetProperty("apellido").GetString());
        Assert.Equal(second.Email, row.GetProperty("email").GetString());
        Assert.Equal("NoPayments", row.GetProperty("paymentStatus").GetString());
        Assert.Equal("NoAccount", row.GetProperty("appAccessState").GetString());
        foreach (var field in new[] { "paidThrough", "lastPaidOn", "lastPaymentMethod", "accessActivatedAt", "lastInvitedAt" })
            Assert.Equal(JsonValueKind.Null, row.GetProperty(field).ValueKind);
        var activeMatches = await ReadRosterAsync(client, "?search=ana%25_&activo=true&paymentStatus=NoPayments&appAccessState=NoAccount");
        Assert.Equal(first.Id, Assert.Single(activeMatches.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
        Assert.Equal(1, activeMatches.GetProperty("totalCount").GetInt32());
        Assert.Equal(20, activeMatches.GetProperty("pageSize").GetInt32());
        Assert.Empty((await ReadRosterAsync(client, "?search=match-only")).GetProperty("items").EnumerateArray());
        var legacy = await client.GetFromJsonAsync<JsonElement>("/api/students?search=match-only");
        Assert.Equal(emailOnly.Id, Assert.Single(legacy.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
        var all = await ReadRosterAsync(client);
        Assert.Equal(new[] { first.Id, second.Id, third.Id, emailOnly.Id }, all.GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetInt32()));
        var empty = await ReadRosterAsync(client, "?page=2147483647&pageSize=1");
        Assert.Empty(empty.GetProperty("items").EnumerateArray());
        Assert.Equal(4, empty.GetProperty("totalCount").GetInt32());
        Assert.Equal(4, (await ReadRosterAsync(client, "?pageSize=100")).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task StudentRoster_SearchReturnsExactAccentedName()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        using var client = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var expected = RosterFicha(db, gym, "José", "Pérez");
        RosterFicha(db, gym, "José María", "Pérez");
        RosterFicha(db, await app.GymAsync(), "José", "Pérez");
        await db.SaveChangesAsync();

        var roster = await ReadRosterAsync(client, "?search=" + Uri.EscapeDataString("José Pérez"));
        Assert.Equal(1, roster.GetProperty("totalCount").GetInt32());
        Assert.Equal(expected.Id, Assert.Single(roster.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
    }

    [Theory]
    [InlineData("appAccessState=PendingInvitation%2CActive")]
    [InlineData("appAccessState=PendingInvitation&appAccessState=Active")]
    [InlineData("paymentStatus=Expired%2CExpiringSoon")]
    [InlineData("paymentStatus=Expired&paymentStatus=ExpiringSoon")]
    [InlineData("activo=true&activo=false")]
    [InlineData("sort=Student&sort=LastPayment")]
    public async Task StudentRoster_RejectsMultipleValuesForOneStateFilter(string query)
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        using var client = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var ficha = RosterFicha(db, gym, "Ana", "Pérez");
        await db.SaveChangesAsync();

        using var response = await client.GetAsync($"{RosterPath}?{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.Equal("La solicitud contiene datos no válidos.", problem.GetProperty("title").GetString());
        var roster = await ReadRosterAsync(client, "?activo=true&paymentStatus=NoPayments&appAccessState=NoAccount");
        Assert.Equal(1, roster.GetProperty("totalCount").GetInt32());
        Assert.Equal(ficha.Id, Assert.Single(roster.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=2147483647&pageSize=2")]
    [InlineData("activo=1")]
    [InlineData("paymentStatus=100")]
    [InlineData("paymentStatus=missing")]
    [InlineData("appAccessState=100")]
    [InlineData("appAccessState=missing")]
    [InlineData("sort=100")]
    [InlineData("sort=missing")]
    [InlineData("search=")]
    public async Task StudentRoster_RejectsInvalidQueryWithoutChangingTheRoster(string query)
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        using var client = await app.LoginAsync(await app.GymAsync(), AccountRole.Trainer);
        if (query == "search=") query += new string('a', 321);
        using var response = await client.GetAsync($"{RosterPath}?{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.Equal(query == "page=2147483647&pageSize=2" ? "Los datos del alumno no son válidos." :
            "La solicitud contiene datos no válidos.", problem.GetProperty("title").GetString());
        Assert.Equal(0, (await ReadRosterAsync(client)).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task StudentRoster_DeniesAnonymousStudentsAndRevokedSelectedStaff()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        using var anonymous = app.Client();
        using var student = await app.LoginAsync(gym, AccountRole.Student);
        using var trainer = await app.LoginAsync(gym, AccountRole.Trainer);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = db.GymMemberships.Single(m => m.GymId == gym && m.Role == AccountRole.Trainer);
            membership.IsBlocked = true;
            membership.IsEnabled = false;
            membership.Revision = Guid.NewGuid();
            await db.SaveChangesAsync();
        }
        foreach (var (client, status) in new[] { (anonymous, HttpStatusCode.Unauthorized), (student, HttpStatusCode.Forbidden), (trainer, HttpStatusCode.Unauthorized) })
        {
            using var response = await client.GetAsync(RosterPath);
            Assert.Equal(status, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
        }
    }

    [Fact]
    public async Task StudentRoster_CoverageMatchesPaymentEndpointAtBusinessDateBoundariesAndIgnoresVoids()
    {
        var clock = new RosterClock(RosterNow);
        await using var app = await TestApp.CreateAsync(rosterClock: clock);
        var gym = await app.GymAsync();
        using var client = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var none = RosterFicha(db, gym, "No", "Payment");
        var endsInNine = RosterFicha(db, gym, "Current", "Payment");
        var endsInSix = RosterFicha(db, gym, "Soon", "Payment", active: false);
        var lastCoveredDay = RosterFicha(db, gym, "Last Day", "Payment");
        var expiresToday = RosterFicha(db, gym, "Expired", "Payment");
        var tied = RosterFicha(db, gym, "Tie", "Payment");
        var price = new GymPassPrice { GymId = gym, AmountCents = 1000, EffectiveFrom = RosterToday.AddDays(-100), CreatedAt = RosterNow, CreatedBy = "actor" };
        db.GymPassPrices.Add(price);
        await db.SaveChangesAsync();
        foreach (var (ficha, days) in new[] { (endsInNine, 9), (endsInSix, 6), (lastCoveredDay, 1), (expiresToday, 0), (tied, 6) })
            AddRosterPayment(db, ficha, price.Id, RosterToday.AddDays(days));
        AddRosterPayment(db, endsInSix, price.Id, RosterToday.AddDays(36), sequence: 2, isVoid: true);
        AddRosterPayment(db, none, price.Id, RosterToday.AddDays(25), isVoid: true);
        await db.SaveChangesAsync();

        foreach (var afterMidnight in new[] { false, true })
        {
            if (afterMidnight) clock.UtcNow = RosterNow.AddSeconds(1);
            var page = await ReadRosterAsync(client);
            Assert.Equal(afterMidnight ? "2026-11-16" : "2026-11-15", page.GetProperty("businessDate").GetString());
            var rows = page.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(new[] { expiresToday.Id, lastCoveredDay.Id, endsInSix.Id, tied.Id, endsInNine.Id, none.Id }, rows.Select(r => r.GetProperty("id").GetInt32()));
            Assert.Equal(afterMidnight ? new[] { "Expired", "Expired", "ExpiringSoon", "ExpiringSoon", "ExpiringSoon", "NoPayments" } :
                new[] { "Expired", "ExpiringSoon", "ExpiringSoon", "ExpiringSoon", "Current", "NoPayments" }, rows.Select(r => r.GetProperty("paymentStatus").GetString()));
            var legacy = await client.GetFromJsonAsync<JsonElement>("/api/payments");
            Assert.Equal(rows.Length, legacy.GetProperty("totalCount").GetInt32());
            var legacyRows = legacy.GetProperty("items").EnumerateArray().ToDictionary(p => p.GetProperty("studentId").GetInt32());
            foreach (var row in rows)
            {
                var payment = legacyRows[row.GetProperty("id").GetInt32()];
                Assert.Equal(((PaymentStatus)payment.GetProperty("status").GetInt32()).ToString(), row.GetProperty("paymentStatus").GetString());
                Assert.Equal(payment.GetProperty("paidThrough").GetString(), row.GetProperty("paidThrough").GetString());
                var last = payment.GetProperty("lastPayment");
                Assert.Equal(last.ValueKind == JsonValueKind.Null ? null : last.GetProperty("paidOn").GetString(), row.GetProperty("lastPaidOn").GetString());
                Assert.Equal(last.ValueKind == JsonValueKind.Null ? null : ((PaymentMethod)last.GetProperty("method").GetInt32()).ToString(), row.GetProperty("lastPaymentMethod").GetString());
            }
            var expiringInactive = await ReadRosterAsync(client, "?paymentStatus=ExpiringSoon&activo=false");
            Assert.Equal(endsInSix.Id, Assert.Single(expiringInactive.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
        }
    }

    [Fact]
    public async Task StudentRoster_SortsStudentCoverageAndLastPaymentBeforePaging()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        using var client = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var zulu = RosterFicha(db, gym, "Zulu", "Alpha");
        var alpha = RosterFicha(db, gym, "Alpha", "Zulu");
        var noPayment = RosterFicha(db, gym, "Sin", "Pago");
        var price = new GymPassPrice { GymId = gym, AmountCents = 1000, EffectiveFrom = RosterToday.AddDays(-100), CreatedAt = RosterNow, CreatedBy = "actor" };
        db.GymPassPrices.Add(price);
        await db.SaveChangesAsync();
        AddRosterPayment(db, zulu, price.Id, RosterToday.AddDays(20));
        AddRosterPayment(db, alpha, price.Id, RosterToday.AddDays(10));
        await db.SaveChangesAsync();

        var byStudent = await ReadRosterAsync(client, "?sort=Student");
        Assert.Equal(new[] { alpha.Id, noPayment.Id, zulu.Id }, byStudent.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetInt32()));
        var byStudentDescending = await ReadRosterAsync(client, "?sort=Student&descending=true");
        Assert.Equal(new[] { zulu.Id, noPayment.Id, alpha.Id }, byStudentDescending.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetInt32()));
        var byCoverageDescending = await ReadRosterAsync(client, "?descending=true");
        Assert.Equal(new[] { zulu.Id, alpha.Id, noPayment.Id }, byCoverageDescending.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetInt32()));
        var byLastPayment = await ReadRosterAsync(client, "?sort=LastPayment");
        Assert.Equal(new[] { alpha.Id, zulu.Id, noPayment.Id }, byLastPayment.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task StudentRoster_ProjectsAllCoverageFieldsFromHighestValidSequence()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        using var client = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var ficha = RosterFicha(db, gym, "Ana", "Pérez");
        var price = new GymPassPrice { GymId = gym, AmountCents = 1000, EffectiveFrom = RosterToday.AddDays(-100), CreatedAt = RosterNow, CreatedBy = "actor" };
        db.GymPassPrices.Add(price);
        await db.SaveChangesAsync();
        AddRosterPayment(db, ficha, price.Id, RosterToday.AddDays(10), method: PaymentMethod.Card);
        AddRosterPayment(db, ficha, price.Id, RosterToday.AddDays(3), sequence: 2, method: PaymentMethod.Cash);
        await db.SaveChangesAsync();

        var roster = await ReadRosterAsync(client);
        Assert.Equal(1, roster.GetProperty("totalCount").GetInt32());
        var row = Assert.Single(roster.GetProperty("items").EnumerateArray());
        Assert.Equal(ficha.Id, row.GetProperty("id").GetInt32());
        Assert.Equal("ExpiringSoon", row.GetProperty("paymentStatus").GetString());
        Assert.Equal("2026-11-17", row.GetProperty("paidThrough").GetString());
        Assert.Equal("2026-10-19", row.GetProperty("lastPaidOn").GetString());
        Assert.Equal("Cash", row.GetProperty("lastPaymentMethod").GetString());
    }

    [Fact]
    public async Task StudentRoster_AppAdmissionRequiresAnEligibleExplicitLinkOrLatestPendingInvitation()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        var foreign = await app.GymAsync();
        using var client = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var expected = new Dictionary<string, string>();
        foreach (var (name, state, linked, existing, condition) in new[]
        {
            ("Accepted", "Active", true, true, "accepted"),
            ("InactiveAccepted", "AccessSuspended", true, true, "inactive-accepted"),
            ("OtherGym", "InvitationExpired", true, true, "foreign"),
            ("WrongRole", "InvitationExpired", true, true, "wrong-role"),
            ("Blocked", "AccessSuspended", true, true, "blocked"),
            ("Suspended", "AccessSuspended", true, true, "suspended"),
            ("DisabledPerson", "AccessSuspended", true, true, "disabled"),
            ("Unconfirmed", "InvitationExpired", true, false, "accepted"),
            ("NewPending", "PendingInvitation", true, false, "pending"),
            ("ExistingPending", "PendingInvitation", false, true, "pending"),
            ("ExpiredAtNow", "InvitationExpired", true, false, "expired"),
            ("NewerRevoked", "NoAccount", false, true, "revoked"),
            ("NewerConsumed", "InvitationExpired", true, false, "consumed"),
            ("WrongMode", "InvitationExpired", true, false, "wrong-mode"),
            ("InactivePending", "NoAccount", false, true, "inactive-pending"),
            ("PendingBlocked", "AccessSuspended", true, false, "pending-blocked"),
            ("PendingDisabled", "NoAccount", false, true, "pending-disabled"),
            ("EmailOnly", "NoAccount", false, true, "other-ficha"),
            ("StaleSnapshot", "InvitationExpired", true, false, "stale-snapshot")
        })
        {
            var id = Guid.NewGuid().ToString("N");
            var email = $"{name.ToUpperInvariant()}@EXAMPLE.INVALID";
            var account = new IdentityAccount { Id = id, UserName = id, Email = email, NormalizedEmail = email,
                IsEnabled = condition is not ("disabled" or "pending-disabled"), EmailConfirmed = existing, PasswordHash = existing ? "fixture" : null };
            db.Users.Add(account);
            var ficha = RosterFicha(db, gym, name, "Student", active: !condition.StartsWith("inactive", StringComparison.Ordinal), email: email);
            if (linked) ficha.AccountId = id;
            var accepted = condition is "accepted" or "inactive-accepted" or "foreign" or "wrong-role" or "blocked" or "suspended" or "disabled";
            var blocked = condition is "blocked" or "pending-blocked";
            var suspended = condition == "suspended";
            db.GymMemberships.Add(new GymMembership { AccountId = id, GymId = condition == "foreign" ? foreign : gym,
                Role = condition == "wrong-role" ? AccountRole.Trainer : AccountRole.Student,
                IsAccepted = accepted, IsEnabled = accepted && !blocked && !suspended, IsBlocked = blocked, StudentAccessSuspended = suspended });
            await db.SaveChangesAsync();
            if (!accepted)
            {
                var target = ficha;
                if (condition == "other-ficha")
                {
                    target = RosterFicha(db, foreign, "Foreign", name);
                    await db.SaveChangesAsync();
                }
                db.TenantInvitationRequests.Add(new TenantInvitationRequest { GymId = gym, Key = id, AccountId = id,
                    StudentId = target.Id, NormalizedEmail = condition == "stale-snapshot" ? "OLD@EXAMPLE.INVALID" : email, Role = AccountRole.Student });
                AddRosterInvitation(db, gym, id, existing || condition == "wrong-mode", condition, newer: false);
                if (condition is "revoked" or "consumed")
                    AddRosterInvitation(db, gym, id, existing, condition, newer: true);
                await db.SaveChangesAsync();
            }
            expected.Add(name, state);
        }
        var page = await ReadRosterAsync(client);
        Assert.Equal(expected.Count, page.GetProperty("totalCount").GetInt32());
        var rows = page.GetProperty("items").EnumerateArray().ToDictionary(r => r.GetProperty("nombre").GetString()!, r => r.GetProperty("appAccessState").GetString());
        foreach (var (name, state) in expected) Assert.Equal(state, rows[name]);
        var restorable = page.GetProperty("items").EnumerateArray().Where(r => r.GetProperty("accessRestorable").GetBoolean())
            .Select(r => r.GetProperty("nombre").GetString());
        Assert.Equal(["Suspended"], restorable);
        foreach (var state in expected.Values.Distinct())
        {
            var filtered = await ReadRosterAsync(client, $"?appAccessState={state}");
            var matching = expected.Where(pair => pair.Value == state).Select(pair => pair.Key).Order();
            Assert.Equal(matching.Count(), filtered.GetProperty("totalCount").GetInt32());
            Assert.Equal(matching, filtered.GetProperty("items").EnumerateArray().Select(r => r.GetProperty("nombre").GetString()).Order());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StudentRoster_AgreesWithInvitationLifecycleButUsesFichaLinkForTerminalState(bool existingPerson)
    {
        var clock = new RosterClock(RosterNow);
        await using var app = await TestApp.CreateAsync(rosterClock: clock);
        var gym = await app.GymAsync();
        var other = await app.GymAsync();
        using var trainer = await app.LoginAsync(gym, AccountRole.Trainer);
        using var person = existingPerson ? await app.LoginAsync(other, AccountRole.Trainer) : null;
        var recipient = existingPerson ? $"staff-{other}-Trainer@example.invalid" : "new-person@example.invalid";
        using var admin = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var created = await app.PostAsync(admin, Valid());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var student = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using (var scope = app.Factory.Services.CreateScope())
        {
            // Trainers invite only fichas assigned to them.
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var trainerId = (await db.Users.SingleAsync(u => u.Email == $"staff-{gym}-Trainer@example.invalid")).Id;
            db.Add(new StudentTrainerAssignment { GymId = gym, StudentId = student, TrainerAccountId = trainerId });
            await db.SaveChangesAsync();
        }

        const string invitations = "/api/accounts/invitations";
        async Task AssertStates(string rosterState, string invitationState)
        {
            var roster = await ReadRosterAsync(admin);
            var row = Assert.Single(roster.GetProperty("items").EnumerateArray());
            Assert.Equal(student, row.GetProperty("id").GetInt32());
            Assert.Equal(rosterState, row.GetProperty("appAccessState").GetString());
            var list = await trainer.GetFromJsonAsync<JsonElement>(invitations + "?role=Student");
            Assert.Equal(invitationState, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
        }

        using var invite = new HttpRequestMessage(HttpMethod.Post, invitations)
            { Content = JsonContent.Create(TestInvites.Request("roster-parity", recipient, AccountRole.Student, student)) };
        invite.Headers.Add("X-CSRF-TOKEN", await app.TokenAsync(trainer));
        using var issued = await trainer.SendAsync(invite);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var account = (await issued.Content.ReadFromJsonAsync<AccountInvitationResponse>())!.AccountId;
        await AssertStates("PendingInvitation", "Pending");

        using var cancel = new HttpRequestMessage(HttpMethod.Post, $"{invitations}/{account}/cancel?role=Student");
        cancel.Headers.Add("X-CSRF-TOKEN", await app.TokenAsync(trainer));
        using var canceled = await trainer.SendAsync(cancel);
        Assert.Equal(HttpStatusCode.NoContent, canceled.StatusCode);
        Assert.Empty(await canceled.Content.ReadAsStringAsync());
        await AssertStates(existingPerson ? "NoAccount" : "InvitationExpired", "Cancelled");
    }

    [Fact]
    public async Task StudentReactivate_RestoresOnlyGymSuspendedAccessOfAnActiveFicha()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        var other = await app.GymAsync();
        using var admin = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(gym, AccountRole.Trainer);
        using var foreignAdmin = await app.LoginAsync(other, AccountRole.GymAdmin);
        int suspendedId, blockedId;
        using (var seed = app.Factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Student Linked(string name, bool blocked, bool suspended)
            {
                var id = Guid.NewGuid().ToString("N");
                var email = $"{name.ToUpperInvariant()}@EXAMPLE.INVALID";
                db.Users.Add(new IdentityAccount { Id = id, UserName = id, Email = email, NormalizedEmail = email, IsEnabled = true,
                    EmailConfirmed = true, PasswordHash = "fixture" });
                var ficha = RosterFicha(db, gym, name, "Student", email: email);
                ficha.AccountId = id;
                db.GymMemberships.Add(new GymMembership { AccountId = id, GymId = gym, Role = AccountRole.Student, IsAccepted = true,
                    IsEnabled = false, IsBlocked = blocked, StudentAccessSuspended = suspended });
                return ficha;
            }
            var suspended = Linked("Suspended", blocked: false, suspended: true);
            var blocked = Linked("Blocked", blocked: true, suspended: false);
            await db.SaveChangesAsync();
            (suspendedId, blockedId) = (suspended.Id, blocked.Id);
        }
        async Task<GymMembership> Membership(int studentId)
        {
            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var account = await db.Alumnos.AsNoTracking().Where(s => s.Id == studentId).Select(s => s.AccountId).SingleAsync();
            return await db.GymMemberships.AsNoTracking().SingleAsync(m => m.AccountId == account && m.GymId == gym);
        }
        async Task<HttpStatusCode> Reactivate(HttpClient client, int id)
        {
            using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/students/{id}/reactivate");
            request.Headers.Add("X-CSRF-TOKEN", await app.TokenAsync(client));
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }

        var before = await Membership(suspendedId);
        Assert.Equal(HttpStatusCode.Forbidden, await Reactivate(trainer, suspendedId));
        Assert.Equal(HttpStatusCode.NotFound, await Reactivate(foreignAdmin, suspendedId));
        Assert.Equal(before.Revision, (await Membership(suspendedId)).Revision);

        Assert.Equal(HttpStatusCode.OK, await Reactivate(admin, suspendedId));
        var restored = await Membership(suspendedId);
        Assert.False(restored.StudentAccessSuspended);
        Assert.True(restored.IsEnabled);
        Assert.NotEqual(before.Revision, restored.Revision);
        Assert.Equal(HttpStatusCode.OK, await Reactivate(admin, suspendedId));
        Assert.Equal(restored.Revision, (await Membership(suspendedId)).Revision);

        // A blocked membership is not a gym suspension: the call cannot unblock it and the roster keeps it non-restorable.
        var blockedBefore = await Membership(blockedId);
        Assert.Equal(HttpStatusCode.OK, await Reactivate(admin, blockedId));
        var blockedAfter = await Membership(blockedId);
        Assert.True(blockedAfter.IsBlocked);
        Assert.False(blockedAfter.IsEnabled);
        Assert.Equal(blockedBefore.Revision, blockedAfter.Revision);

        var rows = (await ReadRosterAsync(admin)).GetProperty("items").EnumerateArray()
            .ToDictionary(r => r.GetProperty("nombre").GetString()!, r => (r.GetProperty("appAccessState").GetString(), r.GetProperty("accessRestorable").GetBoolean()));
        Assert.Equal(("Active", false), rows["Suspended"]);
        Assert.Equal(("AccessSuspended", false), rows["Blocked"]);
    }

    private static async Task<JsonElement> ReadRosterAsync(HttpClient client, string query = "")
    {
        using var response = await client.GetAsync(RosterPath + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Student RosterFicha(StaticXDbContext db, int gym, string first, string last, bool active = true, string? email = null)
    {
        var student = new Student { GymId = gym, FirstName = first, LastName = last, IsActive = active,
            Email = email ?? $"{Guid.NewGuid():N}@example.invalid" };
        db.Alumnos.Add(student);
        return student;
    }

    private static void AddRosterPayment(StaticXDbContext db, Student ficha, long price, DateOnly end, long sequence = 1, bool isVoid = false, PaymentMethod? method = null)
    {
        var start = end.AddDays(-30);
        db.Payments.Add(new Payment { GymId = ficha.GymId, StudentId = ficha.Id, Sequence = sequence, PriceId = price, AmountCents = 1000,
            PaidOn = start, Method = method ?? (isVoid ? PaymentMethod.Card : PaymentMethod.Transfer),
            CoverageStart = start, ExtensionStart = start, CoverageEndExclusive = end, CreatedAt = RosterNow,
            ActorId = "actor", IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture",
            VoidedAt = isVoid ? RosterNow : null, VoidedBy = isVoid ? "actor" : null, VoidReason = isVoid ? "Canceled" : null });
    }

    private static void AddRosterInvitation(StaticXDbContext db, int gym, string account, bool existing, string condition, bool newer)
    {
        var id = Guid.NewGuid();
        db.ActivationInvitations.Add(new ActivationInvitation { Id = id, GymId = gym, AccountId = account, ExpectedRole = AccountRole.Student,
            TokenHash = id.ToString("N"), RequiresOwnershipAcceptance = existing, ExpiresAt = condition == "expired" ? RosterNow.UtcDateTime : RosterNow.UtcDateTime.AddMinutes(newer ? 10 : 20),
            RevokedAt = newer && condition == "revoked" ? RosterNow.UtcDateTime : null,
            ConsumedAt = newer && condition == "consumed" ? RosterNow.UtcDateTime : null });
        db.ActivationOutbox.Add(new ActivationOutbox { Id = Guid.NewGuid(), InvitationId = id, CreatedAt = RosterNow.UtcDateTime.AddHours(newer ? -1 : -2) });
    }

    private sealed class RosterClock : TimeProvider
    {
        public RosterClock(DateTimeOffset utcNow) { UtcNow = utcNow; }
        public DateTimeOffset UtcNow { get; set; }
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
