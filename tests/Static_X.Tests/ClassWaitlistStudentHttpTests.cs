using System.Net;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string WaitlistMissing = "No se encontró una inscripción vigente en la lista de espera de esta clase.";
    private const string WaitlistClosed = "Ya no se puede cambiar la lista de espera de esta clase.";
    private const string SeatAvailable = "La clase tiene cupos disponibles para reserva directa.";
    private const string AlreadyBooked = "Ya tiene una reserva vigente para esta clase.";
    private const string WaitlistPriority = "La lista de espera tiene prioridad para los cupos disponibles.";

    [Fact]
    public async Task Waitlist_FifoOwnPosition_RejoinAfterLeave_AndProtectReleasedSeats()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var first = await CreateSecondStudentAsync(app);
        using var second = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var booking = Booking(session);
        var queue = QueuePath(session);

        await ExpectAsync(SendAsync(first, HttpMethod.Post, queue), HttpStatusCode.Conflict, SeatAvailable);
        await ExpectAsync(first.GetAsync(queue), HttpStatusCode.NotFound, WaitlistMissing);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, queue), HttpStatusCode.Conflict, AlreadyBooked);
        await ExpectAsync(SendAsync(first, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(first, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        await ExpectAsync(owner.GetAsync(queue + "?studentId=3&gymId=2"), HttpStatusCode.NotFound, WaitlistMissing);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, queue), HttpStatusCode.NotFound, WaitlistMissing);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.Conflict, WaitlistPriority);
        await ExpectAsync(SendAsync(first, HttpMethod.Post, booking), HttpStatusCode.Conflict, WaitlistPriority);
        await ExpectAsync(SendAsync(second, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        await PositionAsync(first, queue, 1);
        await PositionAsync(second, queue, 2);
        await ExpectAsync(SendAsync(first, HttpMethod.Delete, queue), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(first, HttpMethod.Delete, queue), HttpStatusCode.NotFound, WaitlistMissing);
        await PositionAsync(second, queue, 1);
        await ExpectAsync(SendAsync(first, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        await PositionAsync(second, queue, 1);
        await PositionAsync(first, queue, 2);
        await ExpectAsync(SendAsync(first, HttpMethod.Delete, booking), HttpStatusCode.NotFound, BookingMissing);
        await ExpectAsync(SendAsync(second, HttpMethod.Delete, queue), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(first, HttpMethod.Delete, queue), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Waitlist_UncoveredHeadKeepsPosition_ButDoesNotProtectAFreeSeatUntilCovered()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app, coverageEnd: new DateOnly(2026, 12, 4));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var booking = Booking(session);
        var queue = QueuePath(session);
        app.Clock.Now = new DateTimeOffset(2026, 12, 4, 2, 59, 59, TimeSpan.Zero);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        await PositionAsync(waiter, queue, 1);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, queue), HttpStatusCode.Forbidden, CoverageRequired);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, queue), HttpStatusCode.Conflict, SeatAvailable);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
        app.Clock.Now = app.Clock.Now.AddSeconds(-1);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.Conflict, WaitlistPriority);
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Delete, queue), HttpStatusCode.NoContent);
        await ExpectAsync(waiter.GetAsync(queue), HttpStatusCode.NotFound, WaitlistMissing);
    }

    [Fact]
    public async Task Waitlist_StartIsExclusive_AndCancellationRollsBackQueueClosureWithTheClass()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var booking = Booking(session);
        var queue = QueuePath(session);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        app.Clock.Now = StartInstant;
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, queue), HttpStatusCode.Conflict, WaitlistClosed);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Delete, queue), HttpStatusCode.Conflict, WaitlistClosed);
        await ExpectAsync(waiter.GetAsync(queue), HttpStatusCode.NotFound, WaitlistMissing);
        app.Clock.Now = StartInstant.AddTicks(-1);
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(new CancelWriteConflict()))));
        using var conflictingAdmin = Client(factory);
        using var login = await app.PostAsync(conflictingAdmin, "/api/account/login", new { email = "GymAdmin@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cancel = $"{Classes}/{session.Id}/cancel";
        await ExpectAsync(SendAsync(conflictingAdmin, HttpMethod.Post, cancel, revision: session.Revision),
            HttpStatusCode.Conflict, "La clase cambió o ya fue cancelada.");
        await PositionAsync(waiter, queue, 1);
        using var cancelled = await SendAsync(admin, HttpMethod.Post, cancel, revision: session.Revision);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        await ExpectAsync(waiter.GetAsync(queue), HttpStatusCode.NotFound, WaitlistMissing);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Delete, queue), HttpStatusCode.NotFound, WaitlistMissing);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, queue), HttpStatusCode.Conflict, WaitlistClosed);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NotFound, BookingMissing);
    }

    [Fact]
    public async Task Waitlist_RequiresSelectedStudentAndCsrf_AndHidesForeignClasses()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var anonymous = Client(app.Factory);
        var queue = QueuePath(await ScheduleAsync(app, admin));
        using (var scope = Scope(app, out var db))
        {
            db.GymMemberships.AddRange(
                new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsEnabled = true, IsAccepted = true },
                new GymMembership { AccountId = "Trainer", GymId = 2, Role = AccountRole.Trainer, IsEnabled = true, IsAccepted = true },
                new GymMembership { AccountId = "Student", GymId = 2, Role = AccountRole.Student, IsEnabled = true, IsAccepted = true });
            await db.SaveChangesAsync();
        }
        using var unselected = await app.LoginAsync(AccountRole.Student);
        using var foreignAdmin = await app.LoginAsync(AccountRole.GymAdmin);
        using var selection = await app.PostAsync(foreignAdmin, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        var foreign = QueuePath(await ScheduleAsync(app, foreignAdmin));
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Delete })
        {
            await ExpectAsync(SendAsync(anonymous, method, queue, csrf: false), HttpStatusCode.Unauthorized);
            foreach (var unauthorized in new[] { admin, trainer, platform, unselected })
                await ExpectAsync(SendAsync(unauthorized, method, queue), HttpStatusCode.Forbidden);
            if (method != HttpMethod.Get)
            {
                using var noCsrf = await SendAsync(student, method, queue, csrf: false);
                Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
                Assert.True(noCsrf.Headers.CacheControl?.NoStore);
            }
            await ExpectAsync(SendAsync(student, method, QueuePath((Guid.Empty, Guid.Empty))), HttpStatusCode.BadRequest,
                "El identificador de la clase no es válido.");
            var missingTitle = method == HttpMethod.Post ? "No se encontró la clase." : WaitlistMissing;
            await ExpectAsync(SendAsync(student, method, foreign), HttpStatusCode.NotFound, missingTitle);
            await ExpectAsync(SendAsync(student, method, QueuePath((Guid.NewGuid(), Guid.Empty))), HttpStatusCode.NotFound, missingTitle);
        }
        await ExpectAsync(student.GetAsync(queue), HttpStatusCode.NotFound, WaitlistMissing);
    }

    [Theory]
    [InlineData("role")]
    [InlineData("ficha")]
    [InlineData("latest payment")]
    [InlineData("existing seat")]
    public async Task Waitlist_PrioritySkipsEntriesThatAreNoLongerEligible(string change)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var waiter = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin, capacity: change == "existing seat" ? 2 : 1);
        var booking = Booking(session);
        var queue = QueuePath(session);
        using var secondOwner = change == "existing seat" ? await CreateSecondStudentAsync(app, "ThirdStudent", 4) : null;
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        if (secondOwner is not null)
            await ExpectAsync(SendAsync(secondOwner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.Conflict, WaitlistPriority);
        using (var scope = Scope(app, out var db))
        {
            if (change == "role")
                await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == "SecondStudent")
                    .ExecuteUpdateAsync(update => update.SetProperty(m => m.Role, AccountRole.Trainer));
            else if (change == "ficha")
                await db.Alumnos.Where(s => s.GymId == 1 && s.Id == 3)
                    .ExecuteUpdateAsync(update => update.SetProperty(s => s.IsActive, false));
            else if (change == "existing seat")
            {
                // An existing seat can coexist temporarily with a retained entry after a coverage lapse.
                db.ClassBookings.Add(new ClassBooking
                {
                    Id = Guid.NewGuid(), GymId = 1, ClassId = session.Id, StudentId = 3, ReservedAt = app.Clock.Now
                });
                await db.SaveChangesAsync();
                await ExpectAsync(SendAsync(secondOwner!, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
            }
            else
            {
                // Older coverage still overlaps today; the newer interval has not yet started.
                var previous = await db.Payments.AsNoTracking().SingleAsync(p => p.GymId == 1 && p.StudentId == 3);
                var start = new DateOnly(2026, 12, 7);
                db.Payments.Add(new Payment
                {
                    GymId = 1, StudentId = 3, Sequence = 2, PriceId = previous.PriceId, AmountCents = previous.AmountCents,
                    PaidOn = previous.PaidOn, Method = previous.Method, ExtensionStart = start, CoverageStart = start,
                    CoverageEndExclusive = start.AddMonths(1), ActorId = "GymAdmin", CreatedAt = app.Clock.Now,
                    IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture"
                });
                await db.SaveChangesAsync();
                await PositionAsync(waiter, queue, 1);
            }
        }
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        if (change == "latest payment")
        {
            await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
            using (var scope = Scope(app, out var db))
                await db.Payments.Where(p => p.GymId == 1 && p.StudentId == 3 && p.Sequence == 2)
                    .ExecuteUpdateAsync(update => update.SetProperty(p => p.VoidedAt, app.Clock.Now)
                        .SetProperty(p => p.VoidedBy, "GymAdmin").SetProperty(p => p.VoidReason, "Fixture"));
            await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.Conflict, WaitlistPriority);
            await PositionAsync(waiter, queue, 1);
        }
    }

    private static string QueuePath((Guid Id, Guid Revision) session) => $"/api/student/me/classes/{session.Id}/waitlist";

    private static async Task PositionAsync(HttpClient student, string queue, int expected)
    {
        using var response = await student.GetAsync(queue);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal($"{{\"position\":{expected}}}", await response.Content.ReadAsStringAsync());
    }
}
