using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string Classes = "/api/classes";
    private const string Start = "2026-12-04T12:00:00Z";
    private const string End = "2026-12-04T13:00:00Z";
    private const string CoverageRequired = "Se requiere cobertura de pagos vigente.";
    private const string BookingMissing = "No se encontró una reserva vigente para esta clase.";
    private const string BookingClosed = "Ya no se puede cambiar la reserva de esta clase.";
    private const string Full = "La clase no tiene cupos disponibles.";
    private const string ActiveBookings = "No se puede cambiar el horario ni reducir el cupo por debajo de las reservas y ofertas vigentes.";
    private static readonly DateTimeOffset StartInstant = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task PlanLimit_UsesLocalClassWeekAndReleasesQuotaOnCancellation()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = Scope(app, out var db))
        {
            var plan = new GymPlan { GymId = 1, Name = "One class", WeeklyBookingLimit = 1 };
            db.Add(plan);
            await db.SaveChangesAsync();
            db.Add(new StudentGymPlan { GymId = 1, StudentId = 1, PlanId = plan.Id });
            await db.SaveChangesAsync();
        }

        async Task<string> SchedulePathAsync(string startsAt, string endsAt)
        {
            using var response = await app.PostAsync(admin, Classes, Input(startsAt, endsAt));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            return $"/api/student/me/classes/{id}/booking";
        }

        var friday = Booking(await ScheduleAsync(app, admin));
        var sunday = await SchedulePathAsync("2026-12-07T02:00:00Z", "2026-12-07T03:00:00Z");
        var monday = await SchedulePathAsync("2026-12-07T03:00:00Z", "2026-12-07T04:00:00Z");
        await ExpectAsync(SendAsync(student, HttpMethod.Post, friday), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, friday), HttpStatusCode.NoContent);
        using var overLimit = await SendAsync(student, HttpMethod.Post, sunday);
        Assert.Equal(HttpStatusCode.Conflict, overLimit.StatusCode);
        Assert.Equal("urn:static-x:weekly-booking-limit", (await overLimit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString());
        await ExpectAsync(SendAsync(student, HttpMethod.Post, monday), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, friday), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, sunday), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Writes_RequireSelectedStudentAndCsrf_AndDoNotTrustSelectors()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var anonymous = Client(app.Factory);
        var session = await ScheduleAsync(app, admin);
        var path = Booking(session);

        using (var other = Scope(app, out var db))
        {
            db.GymMemberships.Add(new GymMembership { AccountId = "Student", GymId = 2, Role = AccountRole.Student, IsEnabled = true, IsAccepted = true });
            await db.SaveChangesAsync();
        }
        using var unselected = await app.LoginAsync(AccountRole.Student);
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Delete })
        {
            await ExpectAsync(SendAsync(anonymous, method, path, csrf: false), HttpStatusCode.Unauthorized);
            foreach (var unauthorized in new[] { admin, trainer, platform, unselected })
                await ExpectAsync(SendAsync(unauthorized, method, path), HttpStatusCode.Forbidden);
            using var noCsrf = await SendAsync(student, method, path, csrf: false);
            Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
            Assert.True(noCsrf.Headers.CacheControl?.NoStore);
            using var invalidId = await SendAsync(student, method, $"/api/student/me/classes/{Guid.Empty}/booking");
            await ProblemAsync(invalidId, HttpStatusCode.BadRequest, "El identificador de la clase no es válido.");
        }
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, path), HttpStatusCode.NotFound, BookingMissing);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path + "?gymId=2&studentId=2&role=GymAdmin"), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, path), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task DuplicateUsesOneSeat_OtherStudentCannotReleaseIt_AndReleasedSeatCanBeRebooked()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var other = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var path = Booking(await ScheduleAsync(app, admin, capacity: 1));
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(other, HttpMethod.Delete, path), HttpStatusCode.NotFound, BookingMissing);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.Conflict, Full);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, path), HttpStatusCode.NotFound, BookingMissing);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.Conflict, Full);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ForeignClassAndForeignFichaCannotBeUsed()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var own = Booking(await ScheduleAsync(app, admin));
        using (var scope = Scope(app, out var db))
        {
            db.GymMemberships.AddRange(
                new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsEnabled = true, IsAccepted = true },
                new GymMembership { AccountId = "Trainer", GymId = 2, Role = AccountRole.Trainer, IsEnabled = true, IsAccepted = true },
                new GymMembership { AccountId = "Student", GymId = 2, Role = AccountRole.Student, IsEnabled = true, IsAccepted = true });
            await db.SaveChangesAsync();
        }
        using var foreignAdmin = await app.LoginAsync(AccountRole.GymAdmin);
        using var selected = await app.PostAsync(foreignAdmin, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        var foreign = Booking(await ScheduleAsync(app, foreignAdmin));
        await ExpectAsync(SendAsync(student, HttpMethod.Post, foreign), HttpStatusCode.NotFound, "No se encontró la clase.");
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, foreign), HttpStatusCode.NotFound, BookingMissing);
        using var otherGym = await app.LoginAsync(AccountRole.Student);
        using var selectedOther = await app.PostAsync(otherGym, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selectedOther.StatusCode);
        await ExpectAsync(SendAsync(otherGym, HttpMethod.Post, foreign), HttpStatusCode.Forbidden, CoverageRequired);
        await ExpectAsync(SendAsync(otherGym, HttpMethod.Delete, foreign), HttpStatusCode.NotFound, BookingMissing);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, own), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(otherGym, HttpMethod.Delete, own), HttpStatusCode.NotFound, BookingMissing);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, own), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task LapsedCoverageAllowsOnlyCancellation_AndStartIsExclusive()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1, end: new DateOnly(2026, 12, 4));
        using var student = await app.LoginAsync(AccountRole.Student);
        using var other = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var path = Booking(await ScheduleAsync(app, admin, capacity: 1));
        app.Clock.Now = new DateTimeOffset(2026, 12, 4, 2, 59, 59, TimeSpan.Zero);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path), HttpStatusCode.NoContent);
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path), HttpStatusCode.Forbidden, CoverageRequired);
        await ExpectAsync(student.GetAsync("/api/student/me/classes?from=2026-12-04T00:00:00Z&to=2026-12-05T00:00:00Z"), HttpStatusCode.Forbidden, CoverageRequired);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.Conflict, Full);
        app.Clock.Now = StartInstant.AddTicks(-1);
        await ExpectAsync(SendAsync(student, HttpMethod.Delete, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.NoContent);
        app.Clock.Now = StartInstant;
        await ExpectAsync(SendAsync(other, HttpMethod.Delete, path), HttpStatusCode.Conflict, BookingClosed);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.Conflict, BookingClosed);
        app.Clock.Now = StartInstant.AddTicks(-1);
        await ExpectAsync(SendAsync(other, HttpMethod.Delete, path), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AdminCannotMoveOrUndersize_AndCancellationInvalidatesEverySeat()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var other = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin, capacity: 3);
        var path = Booking(session);
        var adminPath = $"{Classes}/{session.Id}";
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.NoContent);
        foreach (var settings in new[] { Input(start: "2026-12-04T11:59:59Z", capacity: 3), Input(end: "2026-12-04T13:00:01Z", capacity: 3), Input(capacity: 1) })
            await ExpectAsync(SendAsync(admin, HttpMethod.Put, adminPath, settings, session.Revision), HttpStatusCode.Conflict, ActiveBookings);
        using var unchanged = await SendAsync(admin, HttpMethod.Put, adminPath, Input(capacity: 3), session.Revision);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Equal(session.Revision.ToString("N"), Assert.Single(unchanged.Headers.GetValues("X-Class-Revision")));
        using var atCount = await SendAsync(admin, HttpMethod.Put, adminPath, Input(capacity: 2), session.Revision);
        Assert.Equal(HttpStatusCode.OK, atCount.StatusCode);
        var newRevision = Guid.Parse(Assert.Single(atCount.Headers.GetValues("X-Class-Revision")));
        await ExpectAsync(SendAsync(admin, HttpMethod.Post, adminPath + "/cancel", revision: session.Revision), HttpStatusCode.Conflict, "La clase cambió o ya fue cancelada.");
        await ExpectAsync(SendAsync(student, HttpMethod.Post, path), HttpStatusCode.NoContent);
        using var cancelled = await SendAsync(admin, HttpMethod.Post, adminPath + "/cancel", revision: newRevision);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.True((await cancelled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isCancelled").GetBoolean());
        var cancelledRevision = Guid.Parse(Assert.Single(cancelled.Headers.GetValues("X-Class-Revision")));
        using var repeatedCancellation = await SendAsync(admin, HttpMethod.Post, adminPath + "/cancel", revision: cancelledRevision);
        Assert.Equal(HttpStatusCode.OK, repeatedCancellation.StatusCode);
        var inbox = await admin.GetFromJsonAsync<JsonElement>("/api/notifications");
        var notice = Assert.Single(inbox.GetProperty("items").EnumerateArray());
        Assert.Equal("classCancelled", notice.GetProperty("kind").GetString());
        Assert.False(string.IsNullOrWhiteSpace(notice.GetProperty("className").GetString()));
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero), notice.GetProperty("classStartsAt").GetDateTimeOffset());
        Assert.Equal(2, notice.GetProperty("releasedBookings").GetInt32());
        foreach (var owner in new[] { student, other })
        {
            await ExpectAsync(SendAsync(owner, HttpMethod.Delete, path), HttpStatusCode.NotFound, BookingMissing);
            await ExpectAsync(SendAsync(owner, HttpMethod.Post, path), HttpStatusCode.Conflict, BookingClosed);
        }
    }

    [Fact]
    public async Task ClassCancellationPreference_SuppressesFutureNoticesAndSurvivesLegacyPreferenceSave()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        const string preferencesPath = "/api/notifications/preferences";
        var initial = await admin.GetFromJsonAsync<JsonElement>(preferencesPath);
        Assert.True(initial.GetProperty("classCancelled").GetBoolean());
        await ExpectAsync(SendAsync(admin, HttpMethod.Put, preferencesPath,
            new { cashClosingDiscrepancy = true, paymentVoided = true, classCancelled = false }), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(admin, HttpMethod.Put, preferencesPath,
            new { cashClosingDiscrepancy = false, paymentVoided = true }), HttpStatusCode.NoContent);
        var updated = await admin.GetFromJsonAsync<JsonElement>(preferencesPath);
        Assert.False(updated.GetProperty("classCancelled").GetBoolean());
        var session = await ScheduleAsync(app, admin);
        using var cancelled = await SendAsync(admin, HttpMethod.Post, $"{Classes}/{session.Id}/cancel", revision: session.Revision);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>("/api/notifications")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task AdminCancellation_LeavesClassAndSeatsUnchangedWhenTheClassWriteConflicts()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var other = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var path = Booking(session);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, path), HttpStatusCode.NoContent);
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(new CancelWriteConflict()))));
        using var conflictingAdmin = Client(factory);
        using var login = await app.PostAsync(conflictingAdmin, "/api/account/login", new { email = "GymAdmin@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var adminPath = $"{Classes}/{session.Id}";
        await ExpectAsync(SendAsync(conflictingAdmin, HttpMethod.Post, adminPath + "/cancel", revision: session.Revision),
            HttpStatusCode.Conflict, "La clase cambió o ya fue cancelada.");
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>("/api/notifications")).GetProperty("items").EnumerateArray());
        using var unchanged = await SendAsync(admin, HttpMethod.Put, adminPath, Input(), session.Revision);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Equal(session.Revision.ToString("N"), Assert.Single(unchanged.Headers.GetValues("X-Class-Revision")));
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.Conflict, Full);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, path), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("capacity")]
    [InlineData("coverage")]
    [InlineData("voided coverage")]
    [InlineData("start")]
    [InlineData("revision")]
    [InlineData("ficha")]
    [InlineData("cancelled class")]
    public async Task WaitingReserve_RechecksLiveFactsAtTheTransactionBoundary(string change)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1, end: new DateOnly(2026, 12, change == "start" ? 5 : 4));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var other = await CreateSecondStudentAsync(app);
        var session = await ScheduleAsync(app, admin, capacity: 1);
        var path = Booking(session);
        app.Clock.Now = change == "start" ? StartInstant.AddTicks(-1) : new DateTimeOffset(2026, 12, 4, 2, 59, 59, TimeSpan.Zero);
        var gate = new TransactionGate();
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(gate))));
        using var waiting = Client(factory);
        using var login = await app.PostAsync(waiting, "/api/account/login", new { email = "Student@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        gate.Armed = true;
        var pending = SendAsync(waiting, HttpMethod.Post, path);
        try
        {
            if (await Task.WhenAny(gate.Entered.Task, pending).WaitAsync(TimeSpan.FromSeconds(10)) == pending)
            {
                using var premature = await pending;
                Assert.Fail($"The request ended before the tenant transaction: {premature.StatusCode}.");
            }
            switch (change)
            {
                case "capacity":
                    await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.NoContent);
                    break;
                case "coverage":
                case "start":
                    app.Clock.Now = app.Clock.Now.AddTicks(change == "coverage" ? TimeSpan.TicksPerSecond : 1);
                    break;
                case "cancelled class":
                    using (var cancelled = await SendAsync(admin, HttpMethod.Post, $"{Classes}/{session.Id}/cancel", revision: session.Revision))
                        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
                    break;
                case "voided coverage":
                    using (var scope = Scope(app, out var db))
                        await db.Payments.Where(p => p.StudentId == 1).ExecuteUpdateAsync(update => update
                            .SetProperty(p => p.VoidedAt, app.Clock.Now).SetProperty(p => p.VoidedBy, "GymAdmin").SetProperty(p => p.VoidReason, "Fixture"));
                    break;
                default:
                    using (var scope = Scope(app, out var db))
                    {
                        if (change == "revision")
                            await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == "Student")
                                .ExecuteUpdateAsync(update => update.SetProperty(m => m.Revision, Guid.NewGuid()));
                        else
                            await db.Alumnos.Where(s => s.GymId == 1 && s.Id == 1)
                                .ExecuteUpdateAsync(update => update.SetProperty(s => s.AccountId, (string?)null));
                    }
                    break;
            }
        }
        finally { gate.Release.TrySetResult(); }

        switch (change)
        {
            case "capacity":
                await ExpectAsync(pending, HttpStatusCode.Conflict, Full);
                await ExpectAsync(SendAsync(other, HttpMethod.Delete, path), HttpStatusCode.NoContent);
                break;
            case "coverage":
            case "voided coverage":
                await ExpectAsync(pending, HttpStatusCode.Forbidden, CoverageRequired);
                break;
            case "cancelled class":
                await ExpectAsync(pending, HttpStatusCode.Conflict, BookingClosed);
                await ExpectAsync(SendAsync(waiting, HttpMethod.Delete, path), HttpStatusCode.NotFound, BookingMissing);
                return;
            case "start":
                await ExpectAsync(pending, HttpStatusCode.Conflict, BookingClosed);
                app.Clock.Now = StartInstant.AddTicks(-1);
                break;
            default:
                await ExpectAsync(pending, HttpStatusCode.Forbidden);
                break;
        }
        await ExpectAsync(SendAsync(other, HttpMethod.Post, path), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task WaitingCancellation_CannotReleaseTheSeatAfterTheClassStarts()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1, end: new DateOnly(2026, 12, 4));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var path = Booking(await ScheduleAsync(app, admin));
        var gate = new TransactionGate();
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(gate))));
        using var waiting = Client(factory);
        using var login = await app.PostAsync(waiting, "/api/account/login", new { email = "Student@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await ExpectAsync(SendAsync(waiting, HttpMethod.Post, path), HttpStatusCode.NoContent);
        app.Clock.Now = StartInstant.AddTicks(-1);
        gate.Armed = true;
        var pending = SendAsync(waiting, HttpMethod.Delete, path);
        try
        {
            if (await Task.WhenAny(gate.Entered.Task, pending).WaitAsync(TimeSpan.FromSeconds(10)) == pending)
            {
                using var premature = await pending;
                Assert.Fail($"The request ended before the tenant transaction: {premature.StatusCode}.");
            }
            app.Clock.Now = StartInstant;
        }
        finally { gate.Release.TrySetResult(); }

        await ExpectAsync(pending, HttpStatusCode.Conflict, BookingClosed);
        app.Clock.Now = StartInstant.AddTicks(-1);
        await ExpectAsync(SendAsync(waiting, HttpMethod.Delete, path), HttpStatusCode.NoContent);
    }

    private static object Input(string start = Start, string end = End, int capacity = 1) =>
        new { name = "Fuerza", startsAt = start, endsAt = end, capacity, trainerAccountId = "Trainer" };

    private static string Booking((Guid Id, Guid Revision) session) => $"/api/student/me/classes/{session.Id}/booking";

    private static async Task<(Guid Id, Guid Revision)> ScheduleAsync(PaymentHttpApp app, HttpClient admin, int capacity = 1)
    {
        using var response = await app.PostAsync(admin, Classes, Input(capacity: capacity));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (session.GetProperty("id").GetGuid(), session.GetProperty("revision").GetGuid());
    }

    private static async Task<HttpClient> CreateSecondStudentAsync(PaymentHttpApp app, string accountId = "SecondStudent", int studentId = 3, DateOnly? coverageEnd = null)
    {
        var email = $"{accountId.ToLowerInvariant()}@example.invalid";
        using (var scope = Scope(app, out var db))
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
            var person = new IdentityAccount { Id = accountId, UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(person, "CorrectPassword1!")).Succeeded);
            db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = person.Id, Role = AccountRole.Student, IsEnabled = true, IsAccepted = true });
            db.Alumnos.Add(new Student { GymId = 1, Id = studentId, AccountId = person.Id, FirstName = "Second", LastName = "Student", Email = person.Email });
            await db.SaveChangesAsync();
        }
        await SeedCoverageAsync(app, studentId, coverageEnd);
        var client = Client(app.Factory);
        using var login = await app.PostAsync(client, "/api/account/login", new { email, password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task SeedCoverageAsync(PaymentHttpApp app, int studentId, DateOnly? end = null)
    {
        using var scope = Scope(app, out var db);
        var price = await db.GymPassPrices.SingleAsync(p => p.GymId == 1);
        var start = new DateOnly(2026, 11, 15);
        db.Payments.Add(new Payment
        {
            GymId = 1, StudentId = studentId, Sequence = 1, PriceId = price.Id, AmountCents = price.AmountCents,
            PaidOn = start, Method = PaymentMethod.Cash, ExtensionStart = start, CoverageStart = start,
            CoverageEndExclusive = end ?? new DateOnly(2026, 12, 6), ActorId = "GymAdmin",
            CreatedAt = app.Clock.Now, IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture"
        });
        await db.SaveChangesAsync();
    }

    private static IServiceScope Scope(PaymentHttpApp app, out StaticXDbContext db)
    {
        var scope = app.Factory.Services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        return scope;
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null,
        Guid? revision = null, bool csrf = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (revision.HasValue) request.Headers.Add("X-Class-Revision", revision.Value.ToString("N"));
        if (csrf) request.Headers.Add("X-CSRF-TOKEN", (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString());
        return await client.SendAsync(request);
    }

    private static async Task ExpectAsync(Task<HttpResponseMessage> request, HttpStatusCode status, string? title = null)
    {
        using var response = await request;
        if (title is not null) await ProblemAsync(response, status, title);
        else
        {
            Assert.Equal(status, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Empty(await response.Content.ReadAsStringAsync());
        }
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.Equal(title, problem.GetProperty("title").GetString());
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.False(response.Headers.Contains("X-Class-Revision"));
    }

    private sealed class CancelWriteConflict : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<GymClassSession>().Any(entry =>
                    entry.State == EntityState.Modified && entry.Entity.IsCancelled) == true)
                throw new DbUpdateConcurrencyException("Fixture class write conflict.");
            return ValueTask.FromResult(result);
        }
    }

    private sealed class TransactionGate : DbTransactionInterceptor
    {
        public bool Armed { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection,
            TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            if (Armed && Entered.TrySetResult()) await Release.Task.WaitAsync(cancellationToken);
            return result;
        }
    }
}
