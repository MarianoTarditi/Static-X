using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string OfferMissing = "No se encontró una oferta para esta clase.";
    private const string OfferClosed = "La oferta ya no está disponible.";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Offer_ExpiredDeclineAndOwnLeaveCloseHistoryWithoutRestoringQueuePriority(bool leave)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        app.Clock.Now = hold.ExpiresAt;
        await ExpectAsync(SendAsync(waiter, leave ? HttpMethod.Delete : HttpMethod.Post,
            leave ? QueuePath(session) : OfferAction(session.Id, hold.Id, "decline")),
            leave ? HttpStatusCode.NotFound : HttpStatusCode.Conflict, leave ? WaitlistMissing : OfferClosed);
        using var scope = Scope(app, out var db);
        Assert.Equal(ClassWaitlistHoldClosureReason.Expired, (await db.ClassWaitlistHolds.SingleAsync()).ClosureReason);
        Assert.Equal(ClassWaitlistClosureReason.OfferExpired, (await db.ClassWaitlistEntries.SingleAsync()).ClosureReason);
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
    }

    [Fact]
    public async Task Offer_OwnerCannotReserveAnAdditionalUnheldSeatInsteadOfConfirmingTheExactOffer()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin, capacity: 2);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, Booking(session)), HttpStatusCode.Conflict, WaitlistPriority);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.NoContent);
        await AssertOfferCountsAsync(admin, session.Id, 1, 1);
    }

    [Fact]
    public async Task PlanLimit_HoldDoesNotCountAndConfirmationRechecksTheWeeklyQuota()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = Scope(app, out var db))
        {
            var plan = new GymPlan { GymId = 1, Name = "One class", WeeklyBookingLimit = 1 };
            db.Add(plan);
            await db.SaveChangesAsync();
            db.Add(new StudentGymPlan { GymId = 1, StudentId = 3, PlanId = plan.Id });
            await db.SaveChangesAsync();
        }

        var offered = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, offered.Id, 3);
        using var scheduled = await app.PostAsync(admin, Classes, Input("2026-12-05T12:00:00Z", "2026-12-05T13:00:00Z"));
        Assert.Equal(HttpStatusCode.Created, scheduled.StatusCode);
        var other = (await scheduled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var otherBooking = $"/api/student/me/classes/{other}/booking";
        var confirm = OfferAction(offered.Id, hold.Id, "confirm");

        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, otherBooking), HttpStatusCode.NoContent);
        using var denied = await SendAsync(waiter, HttpMethod.Post, confirm);
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        Assert.Equal("urn:static-x:weekly-booking-limit", (await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString());
        await ExpectAsync(SendAsync(waiter, HttpMethod.Delete, otherBooking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, confirm), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, confirm), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Offer_LastSeatIsHeld_NotEnrolled_AndConfirmationIsExactAndRepeatSafe()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        using (var read = await waiter.GetAsync(OfferPath(session.Id)))
        {
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            Assert.True(read.Headers.CacheControl?.NoStore);
            var json = await read.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(new[] { "expiresAt", "offerId" }, json.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(hold.Id, json.GetProperty("offerId").GetGuid());
            Assert.Equal(hold.ExpiresAt, json.GetProperty("expiresAt").GetDateTimeOffset());
        }
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, Booking(session)), HttpStatusCode.Conflict, Full);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        await AssertOfferCountsAsync(admin, session.Id, 0, 0);
        using (var roster = await admin.GetAsync($"{Classes}/{session.Id}/enrollees"))
            Assert.Empty((await roster.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray());
        using (var agenda = await waiter.GetAsync("/api/student/me/classes?from=2026-12-04T00:00:00Z&to=2026-12-05T00:00:00Z"))
        {
            Assert.Equal(HttpStatusCode.OK, agenda.StatusCode);
            Assert.Equal(0, (await agenda.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("availableSeats").GetInt32());
        }
        await ExpectAsync(owner.GetAsync(OfferPath(session.Id) + "?studentId=3&gymId=1"), HttpStatusCode.NotFound, OfferMissing);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.NotFound, OfferMissing);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, Guid.NewGuid(), "confirm")), HttpStatusCode.NotFound, OfferMissing);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.NoContent);
        await AssertOfferCountsAsync(admin, session.Id, 1, 0);
        using var scope = Scope(app, out var db);
        Assert.Equal(1, await db.ClassBookings.CountAsync(b => b.ClassId == session.Id && b.ReleasedAt == null));
        Assert.Equal(ClassWaitlistHoldClosureReason.Confirmed, (await db.ClassWaitlistHolds.SingleAsync()).ClosureReason);
        Assert.Equal(ClassWaitlistClosureReason.OfferConfirmed, (await db.ClassWaitlistEntries.SingleAsync(e => e.Id == hold.EntryId)).ClosureReason);
        Assert.Equal(app.Clock.Now, (await db.ClassWaitlistHolds.SingleAsync()).ClosedAt);
        Assert.Equal(app.Clock.Now, (await db.ClassWaitlistEntries.SingleAsync(e => e.Id == hold.EntryId)).ClosedAt);
        Assert.Equal(app.Clock.Now, (await db.ClassBookings.SingleAsync()).ReservedAt);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task Offer_ExpiryIsStrict_ExpiredEntryCannotRegainPriority_AndRejoinIsAtTail(int ticks, bool succeeds)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        await ExpectAsync(SendAsync(next, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        app.Clock.Now = hold.ExpiresAt.AddTicks(ticks);
        await AssertOfferCountsAsync(admin, session.Id, 0, succeeds ? 0 : 1);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")),
            succeeds ? HttpStatusCode.NoContent : HttpStatusCode.Conflict, succeeds ? null : OfferClosed);
        await AssertOfferCountsAsync(admin, session.Id, succeeds ? 1 : 0, succeeds ? 0 : 1);
        if (succeeds) return;
        await ExpectAsync(waiter.GetAsync(OfferPath(session.Id)), HttpStatusCode.NotFound, OfferMissing);
        await PositionAsync(next, QueuePath(session), 1);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        await PositionAsync(waiter, QueuePath(session), 2);
        foreach (var action in new[] { "confirm", "decline" })
            await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, action)), HttpStatusCode.Conflict, OfferClosed);
        await PositionAsync(waiter, QueuePath(session), 2);
        using var scope = Scope(app, out var db);
        Assert.Equal(ClassWaitlistHoldClosureReason.Expired, (await db.ClassWaitlistHolds.SingleAsync()).ClosureReason);
        Assert.Equal(ClassWaitlistClosureReason.OfferExpired, (await db.ClassWaitlistEntries.SingleAsync(e => e.Id == hold.EntryId)).ClosureReason);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Offer_ClassStartClampsDeadline_AndSqlitePreservesFractionalExpiryTicks(int ticks)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        app.Clock.Now = StartInstant.AddMinutes(-5);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        Assert.Equal(StartInstant, hold.ExpiresAt);
        app.Clock.Now = StartInstant.AddTicks(ticks);
        await AssertOfferCountsAsync(admin, session.Id, 0, ticks < 0 ? 0 : 1);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")),
            ticks < 0 ? HttpStatusCode.NoContent : HttpStatusCode.Conflict, ticks < 0 ? null : OfferClosed);
    }

    [Fact]
    public async Task Offer_UnresolvedExpiryDoesNotRegainPriority_AndJoinClosesItBeforeAddingTailEntry()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        app.Clock.Now = app.Clock.Now.AddTicks(1);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        app.Clock.Now = hold.ExpiresAt.AddTicks(-1);
        await AssertOfferCountsAsync(admin, session.Id, 0, 0);
        app.Clock.Now = hold.ExpiresAt;
        await AssertOfferCountsAsync(admin, session.Id, 0, 1);
        await ExpectAsync(waiter.GetAsync(QueuePath(session)), HttpStatusCode.NotFound, WaitlistMissing);
        Assert.Empty((await ReadAdminQueueAsync(admin, AdminQueue(session.Id))).GetProperty("items").EnumerateArray());
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, Booking(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        await PositionAsync(waiter, QueuePath(session), 1);
        using var scope = Scope(app, out var db);
        var entries = await db.ClassWaitlistEntries.OrderBy(e => e.Sequence).ToArrayAsync();
        Assert.Equal(2, entries.Length);
        Assert.Equal((hold.EntryId, ClassWaitlistClosureReason.OfferExpired), (entries[0].Id, entries[0].ClosureReason));
        Assert.True(entries[1].Sequence > entries[0].Sequence);
        Assert.Null(entries[1].ClosedAt);
        Assert.Equal(ClassWaitlistHoldClosureReason.Expired, (await db.ClassWaitlistHolds.SingleAsync()).ClosureReason);
    }

    [Fact]
    public async Task Offer_ActionsRequireSelectedStudentCsrf_AndNeverTrustForeignTenantOrOwnIdSelectors()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var anonymous = Client(app.Factory);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        using (var scope = Scope(app, out var db))
        {
            db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "SecondStudent", Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
            await db.Alumnos.Where(s => s.Id == 2).ExecuteUpdateAsync(update => update.SetProperty(s => s.AccountId, "SecondStudent"));
            await db.SaveChangesAsync();
        }
        using var unselected = Client(app.Factory);
        using (var login = await app.PostAsync(unselected, "/api/account/login", new { email = "secondstudent@example.invalid", password = "CorrectPassword1!" }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        foreach (var (method, path) in new[] { (HttpMethod.Get, OfferPath(session.Id)),
            (HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), (HttpMethod.Post, OfferAction(session.Id, hold.Id, "decline")) })
        {
            await ExpectAsync(SendAsync(anonymous, method, path, csrf: false), HttpStatusCode.Unauthorized);
            foreach (var unauthorized in new[] { admin, trainer, platform, unselected })
                await ExpectAsync(SendAsync(unauthorized, method, path), HttpStatusCode.Forbidden);
            await ExpectAsync(SendAsync(student, method, path + "?gymId=1&studentId=3"), HttpStatusCode.NotFound, OfferMissing);
            if (method == HttpMethod.Post)
            {
                using var noCsrf = await SendAsync(waiter, method, path, csrf: false);
                Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
                Assert.True(noCsrf.Headers.CacheControl?.NoStore);
            }
        }
        using (var selected = await app.PostAsync(unselected, "/api/account/memberships/select", new { gymId = 2 }))
            Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        await ExpectAsync(unselected.GetAsync(OfferPath(session.Id)), HttpStatusCode.NotFound, OfferMissing);
        foreach (var action in new[] { "confirm", "decline" })
        {
            await ExpectAsync(SendAsync(unselected, HttpMethod.Post, OfferAction(session.Id, hold.Id, action)),
                action == "confirm" ? HttpStatusCode.Forbidden : HttpStatusCode.NotFound, action == "confirm" ? CoverageRequired : OfferMissing);
            await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(Guid.NewGuid(), hold.Id, action)), HttpStatusCode.NotFound, OfferMissing);
            await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, Guid.Empty, action)), HttpStatusCode.BadRequest,
                "El identificador de la clase o de la oferta no es válido.");
        }
        await AssertOfferCountsAsync(admin, session.Id, 0, 0);
    }

    [Theory]
    [InlineData("expiry")]
    [InlineData("coverage")]
    [InlineData("revision")]
    [InlineData("ficha")]
    [InlineData("cancellation")]
    [InlineData("decline")]
    [InlineData("confirm")]
    public async Task Offer_ConfirmationRechecksLockedFactsAndCompetingResolution(string change)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        var gate = new TransactionGate();
        using var factory = WithAdminInterceptor(app, gate);
        using var waiting = Client(factory);
        using (var login = await app.PostAsync(waiting, "/api/account/login", new { email = "secondstudent@example.invalid", password = "CorrectPassword1!" }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        gate.Armed = true;
        var pending = SendAsync(waiting, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm"));
        try
        {
            await AwaitAdminTransactionAsync(gate, pending);
            if (change == "expiry") app.Clock.Now = hold.ExpiresAt;
            else if (change == "cancellation")
            {
                using var cancelled = await SendAsync(admin, HttpMethod.Post, $"{Classes}/{session.Id}/cancel", revision: session.Revision);
                Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            }
            else if (change is "confirm" or "decline")
                await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, change)), HttpStatusCode.NoContent);
            else
            {
                using var scope = Scope(app, out var db);
                if (change == "revision")
                    await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == "SecondStudent")
                        .ExecuteUpdateAsync(update => update.SetProperty(m => m.Revision, Guid.NewGuid()));
                else if (change == "ficha")
                    await db.Alumnos.Where(s => s.GymId == 1 && s.Id == 3).ExecuteUpdateAsync(update => update.SetProperty(s => s.AccountId, (string?)null));
                else
                    await db.Payments.Where(p => p.GymId == 1 && p.StudentId == 3).ExecuteUpdateAsync(update => update
                        .SetProperty(p => p.VoidedAt, app.Clock.Now).SetProperty(p => p.VoidedBy, "GymAdmin").SetProperty(p => p.VoidReason, "Fixture"));
            }
        }
        finally { gate.Release.TrySetResult(); }
        if (change == "confirm") await ExpectAsync(pending, HttpStatusCode.NoContent);
        else if (change == "revision") await ExpectAsync(pending, HttpStatusCode.Forbidden);
        else if (change == "ficha") await ExpectAsync(pending, HttpStatusCode.NotFound, OfferMissing);
        else if (change == "coverage") await ExpectAsync(pending, HttpStatusCode.Forbidden, CoverageRequired);
        else await ExpectAsync(pending, HttpStatusCode.Conflict, OfferClosed);
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(change == "confirm" ? 1 : 0, await finalDb.ClassBookings.CountAsync(b => b.ClassId == session.Id && b.ReleasedAt == null));
    }

    [Fact]
    public async Task Offer_ConfirmationFailureRollsBackBookingHoldAndEntryTogether()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        using var factory = WithAdminInterceptor(app, new FailAfterOfferSave());
        using var failing = Client(factory);
        using (var login = await app.PostAsync(failing, "/api/account/login", new { email = "secondstudent@example.invalid", password = "CorrectPassword1!" }))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await ExpectAsync(SendAsync(failing, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.InternalServerError, "Se produjo un error inesperado.");
        using (var scope = Scope(app, out var db))
        {
            Assert.Empty(await db.ClassBookings.ToArrayAsync());
            Assert.Null((await db.ClassWaitlistHolds.SingleAsync()).ClosedAt);
            Assert.Null((await db.ClassWaitlistEntries.SingleAsync()).ClosedAt);
        }
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Delete, Booking(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.Conflict, OfferClosed);
        await AssertOfferCountsAsync(admin, session.Id, 0, 1);
    }

    private sealed class FailAfterOfferSave : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesCompletedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<ClassWaitlistHold>().Any(e => e.Entity.ClosureReason == ClassWaitlistHoldClosureReason.Confirmed) == true)
                throw new DbUpdateException("Fixture failure after offer conversion.");
            return ValueTask.FromResult(result);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Offer_DeclineAndOwnLeaveReleaseHoldWithoutCoverage(bool leave)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app, coverageEnd: new DateOnly(2026, 12, 4));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        app.Clock.Now = new DateTimeOffset(2026, 12, 4, 2, 59, 59, TimeSpan.Zero);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        using (var read = await waiter.GetAsync(OfferPath(session.Id))) Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.Forbidden, CoverageRequired);
        var path = leave ? QueuePath(session) : OfferAction(session.Id, hold.Id, "decline");
        await ExpectAsync(SendAsync(waiter, leave ? HttpMethod.Delete : HttpMethod.Post, path), HttpStatusCode.NoContent);
        if (!leave) await ExpectAsync(SendAsync(waiter, HttpMethod.Post, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, Booking(session)), HttpStatusCode.NoContent);
        using var scope = Scope(app, out var db);
        Assert.Equal(ClassWaitlistHoldClosureReason.Declined, (await db.ClassWaitlistHolds.SingleAsync()).ClosureReason);
        Assert.Equal(ClassWaitlistClosureReason.OfferDeclined, (await db.ClassWaitlistEntries.SingleAsync()).ClosureReason);
    }

    [Fact]
    public async Task Offer_ManualAssignmentUsesOnlyUnheldSeat_AndCannotStealOfferedHead()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var waiter = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        await ExpectAsync(SendAsync(next, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        var staff = AdminQueue(session.Id);
        var page = await ReadAdminQueueAsync(admin, staff);
        var nextId = EntryId(page, 1);
        Assert.Equal(nextId, page.GetProperty("nextEligibleEntryId").GetGuid());
        await ExpectAsync(AssignAsync(admin, staff, hold.EntryId), HttpStatusCode.Conflict, AssignmentChanged);
        await ExpectAsync(AssignAsync(admin, staff, nextId), HttpStatusCode.Conflict, Full);
        using (var resized = await SendAsync(admin, HttpMethod.Put, $"{Classes}/{session.Id}", Input(capacity: 2), session.Revision))
            Assert.Equal(HttpStatusCode.OK, resized.StatusCode);
        await ExpectAsync(AssignAsync(admin, staff, nextId), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.NoContent);
        await AssertOfferCountsAsync(admin, session.Id, 2, 0);
    }

    [Fact]
    public async Task Offer_MoveAndReductionRespectHolds_AndCancellationRollsBackAllClosures()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin, capacity: 2);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        foreach (var settings in new[] { Input(start: "2026-12-04T11:59:59Z", capacity: 2), Input(end: "2026-12-04T13:00:01Z", capacity: 2) })
            await ExpectAsync(SendAsync(admin, HttpMethod.Put, $"{Classes}/{session.Id}", settings, session.Revision), HttpStatusCode.Conflict, ActiveBookings);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, Booking(session)), HttpStatusCode.NoContent);
        foreach (var settings in new[] { Input(capacity: 1), Input(start: "2026-12-04T11:59:59Z", capacity: 2) })
            await ExpectAsync(SendAsync(admin, HttpMethod.Put, $"{Classes}/{session.Id}", settings, session.Revision), HttpStatusCode.Conflict, ActiveBookings);
        using (var factory = WithAdminInterceptor(app, new CancelWriteConflict()))
        using (var failing = await LoginInterceptedAdminAsync(app, factory))
            await ExpectAsync(SendAsync(failing, HttpMethod.Post, $"{Classes}/{session.Id}/cancel", revision: session.Revision),
                HttpStatusCode.Conflict, "La clase cambió o ya fue cancelada.");
        using (var read = await waiter.GetAsync(OfferPath(session.Id))) Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using (var cancelled = await SendAsync(admin, HttpMethod.Post, $"{Classes}/{session.Id}/cancel", revision: session.Revision))
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, OfferAction(session.Id, hold.Id, "confirm")), HttpStatusCode.Conflict, OfferClosed);
        await AssertOfferCountsAsync(admin, session.Id, 0, 2);
        using var scope = Scope(app, out var db);
        Assert.Equal(ClassWaitlistHoldClosureReason.ClassCancelled, (await db.ClassWaitlistHolds.SingleAsync()).ClosureReason);
        Assert.Equal(ClassWaitlistClosureReason.ClassCancelled, (await db.ClassWaitlistEntries.SingleAsync()).ClosureReason);
    }

    private static string OfferPath(Guid id) => $"/api/student/me/classes/{id}/waitlist/offer";
    private static string OfferAction(Guid id, Guid offerId, string action) => $"/api/student/me/classes/{id}/waitlist/offers/{offerId}/{action}";

    private static async Task<ClassWaitlistHold> SeedOfferAsync(PaymentHttpApp app, Guid classId, int studentId)
    {
        using var scope = Scope(app, out var db);
        var sequence = await db.ClassWaitlistEntries.Where(e => e.ClassId == classId).MaxAsync(e => (long?)e.Sequence) ?? 0;
        var entry = new ClassWaitlistEntry { Id = Guid.NewGuid(), GymId = 1, ClassId = classId, StudentId = studentId,
            Sequence = sequence + 1, EnqueuedAt = app.Clock.Now };
        db.ClassWaitlistEntries.Add(entry);
        var session = await db.GymClassSessions.SingleAsync(s => s.Id == classId);
        var deadline = app.Clock.Now.AddMinutes(30);
        var hold = new ClassWaitlistHold { Id = Guid.NewGuid(), GymId = 1, ClassId = classId, StudentId = studentId,
            EntryId = entry.Id, IssuedAt = app.Clock.Now, ExpiresAt = deadline < session.StartsAt ? deadline : session.StartsAt };
        db.ClassWaitlistHolds.Add(hold);
        await db.SaveChangesAsync();
        return hold;
    }

    private static async Task AssertOfferCountsAsync(HttpClient admin, Guid classId, int enrolled, int available)
    {
        using var response = await admin.GetAsync($"{Classes}/{classId}/occupancy");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(enrolled, json.GetProperty("activeReservationCount").GetInt32());
        Assert.Equal(available, json.GetProperty("availableSeats").GetInt32());
    }
}
