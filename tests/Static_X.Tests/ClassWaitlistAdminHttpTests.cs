using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string AssignmentChanged = "La lista de espera cambió o no hay una inscripción elegible.";
    private const string AssignmentClosed = "Ya no se pueden asignar cupos para esta clase.";
    private const string AssignmentInvalid = "El identificador de la inscripción no es válido.";
    private const string QueueInvalid = "El identificador de la clase o la paginación no son válidos.";

    [Fact]
    public async Task AdminWaitlist_FifoHintIsNotAnAssignmentAndExpectedIdCannotLeapfrogOrRetry()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var first = await CreateSecondStudentAsync(app);
        using var second = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        var session = await ScheduleAsync(app, admin);
        var booking = Booking(session);
        var queue = QueuePath(session);
        var staff = AdminQueue(session.Id);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(first, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        var firstId = EntryId(await ReadAdminQueueAsync(admin, staff), 0);
        await ExpectAsync(SendAsync(second, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        var page = await ReadAdminQueueAsync(admin, staff + "?page=2&pageSize=1");
        var secondId = EntryId(page, 0);
        Assert.NotEqual(firstId, secondId);
        Assert.Equal(firstId, page.GetProperty("nextEligibleEntryId").GetGuid());
        Assert.Equal(2, page.GetProperty("page").GetInt32());
        Assert.Equal(1, page.GetProperty("pageSize").GetInt32());
        Assert.False(page.GetProperty("hasMore").GetBoolean());
        Assert.True((await ReadAdminQueueAsync(admin, staff + "?pageSize=1")).GetProperty("hasMore").GetBoolean());

        await ExpectAsync(AssignAsync(admin, staff, firstId), HttpStatusCode.Conflict, Full);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
        using (var resized = await SendAsync(admin, HttpMethod.Put, $"{Classes}/{session.Id}", Input(capacity: 2), session.Revision))
            Assert.Equal(HttpStatusCode.OK, resized.StatusCode);
        await ExpectAsync(AssignAsync(admin, staff, secondId), HttpStatusCode.Conflict, AssignmentChanged);
        await ExpectAsync(AssignAsync(admin, staff, Guid.NewGuid()), HttpStatusCode.Conflict, AssignmentChanged);
        await AssertOccupancyAsync(admin, session.Id, 0);
        await PositionAsync(first, queue, 1);
        await PositionAsync(second, queue, 2);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.Conflict, WaitlistPriority);
        await ExpectAsync(AssignAsync(admin, staff, firstId), HttpStatusCode.NoContent);
        await ExpectAsync(AssignAsync(admin, staff, firstId), HttpStatusCode.Conflict, AssignmentChanged);
        await AssertOccupancyAsync(admin, session.Id, 1);
        await ExpectAsync(first.GetAsync(queue), HttpStatusCode.NotFound, WaitlistMissing);
        await PositionAsync(second, queue, 1);
        Assert.Equal(secondId, EntryId(await ReadAdminQueueAsync(admin, staff), 0));
        await ExpectAsync(AssignAsync(admin, staff, secondId), HttpStatusCode.NoContent);
        await AssertOccupancyAsync(admin, session.Id, 2);
        Assert.Empty((await ReadAdminQueueAsync(admin, staff)).GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData("coverage")]
    [InlineData("role")]
    [InlineData("ficha")]
    public async Task AdminWaitlist_SkipsIneligibleHeadWithoutRemovingIt(string change)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var first = await CreateSecondStudentAsync(app, coverageEnd: new DateOnly(2026, 12, 4));
        using var second = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        var session = await ScheduleAsync(app, admin);
        var booking = Booking(session);
        var queue = QueuePath(session);
        var staff = AdminQueue(session.Id);
        app.Clock.Now = new DateTimeOffset(2026, 12, 4, 2, 59, 59, TimeSpan.Zero);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, booking), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(first, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(second, HttpMethod.Post, queue), HttpStatusCode.NoContent);
        var original = await ReadAdminQueueAsync(admin, staff);
        var firstId = EntryId(original, 0);
        var secondId = EntryId(original, 1);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, booking), HttpStatusCode.NoContent);
        using (var scope = Scope(app, out var db))
        {
            if (change == "coverage") app.Clock.Now = app.Clock.Now.AddSeconds(1);
            if (change == "role")
                await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == "SecondStudent")
                    .ExecuteUpdateAsync(update => update.SetProperty(m => m.Role, AccountRole.Trainer));
            if (change == "ficha")
                await db.Alumnos.Where(s => s.GymId == 1 && s.Id == 3)
                    .ExecuteUpdateAsync(update => update.SetProperty(s => s.IsActive, false));
        }
        var skipped = await ReadAdminQueueAsync(admin, staff);
        Assert.Equal(firstId, EntryId(skipped, 0));
        Assert.Equal(secondId, skipped.GetProperty("nextEligibleEntryId").GetGuid());
        await ExpectAsync(AssignAsync(admin, staff, firstId), HttpStatusCode.Conflict, AssignmentChanged);
        await AssertOccupancyAsync(admin, session.Id, 0);
        await ExpectAsync(AssignAsync(admin, staff, secondId), HttpStatusCode.NoContent);
        await AssertOccupancyAsync(admin, session.Id, 1);
        var retained = await ReadAdminQueueAsync(admin, staff);
        Assert.Equal(firstId, EntryId(retained, 0));
        Assert.Equal(JsonValueKind.Null, retained.GetProperty("nextEligibleEntryId").ValueKind);
        if (change == "coverage")
        {
            await PositionAsync(first, queue, 1);
            app.Clock.Now = app.Clock.Now.AddSeconds(-1);
            Assert.Equal(firstId, (await ReadAdminQueueAsync(admin, staff)).GetProperty("nextEligibleEntryId").GetGuid());
        }
    }

    [Fact]
    public async Task AdminWaitlist_PagesOnlyEntryIdsAndNames_AndBoundsResults()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var staff = AdminQueue(session.Id);
        using (var scope = Scope(app, out var db))
        {
            for (var index = 1; index <= 101; index++)
            {
                var id = 300 - index;
                db.Alumnos.Add(new Student { Id = id, GymId = 1, FirstName = $"Name{index}", LastName = "Surname", Email = $"hidden{index}@example.invalid" });
                db.ClassWaitlistEntries.Add(new ClassWaitlistEntry { Id = Guid.NewGuid(), GymId = 1, ClassId = session.Id,
                    StudentId = id, Sequence = index, EnqueuedAt = app.Clock.Now });
            }
            await db.SaveChangesAsync();
        }
        var defaultPage = await ReadAdminQueueAsync(admin, staff);
        Assert.Equal(1, defaultPage.GetProperty("page").GetInt32());
        Assert.Equal(50, defaultPage.GetProperty("pageSize").GetInt32());
        Assert.Equal(50, defaultPage.GetProperty("items").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, defaultPage.GetProperty("nextEligibleEntryId").ValueKind);
        var maximum = await ReadAdminQueueAsync(admin, staff + "?pageSize=100");
        Assert.True(maximum.GetProperty("hasMore").GetBoolean());
        Assert.Equal(Enumerable.Range(1, 100).Select(i => $"Name{i}"), maximum.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("firstName").GetString()));
        Assert.All(maximum.GetProperty("items").EnumerateArray(), item => Assert.Equal("Surname", item.GetProperty("lastName").GetString()));
        var last = await ReadAdminQueueAsync(admin, staff + "?page=2&pageSize=100");
        Assert.Equal("Name101", Assert.Single(last.GetProperty("items").EnumerateArray()).GetProperty("firstName").GetString());
        Assert.False(last.GetProperty("hasMore").GetBoolean());
        Assert.Empty((await ReadAdminQueueAsync(admin, staff + "?page=100000&pageSize=100")).GetProperty("items").EnumerateArray());
        foreach (var invalid in new[] { "page=0", "page=100001", "page=1&page=2", "pageSize=0", "pageSize=101", "pageSize=", "page=-1" })
            await ExpectAsync(admin.GetAsync($"{staff}?{invalid}"), HttpStatusCode.BadRequest, QueueInvalid);
        await AssertOccupancyAsync(admin, session.Id, 0);
    }

    [Fact]
    public async Task AdminWaitlist_RequiresSelectedAdministratorCsrfAndSameGym()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var anonymous = Client(app.Factory);
        var session = await ScheduleAsync(app, admin);
        var path = AdminQueue(session.Id);
        using (var scope = Scope(app, out var db))
        {
            db.GymMemberships.Add(new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsEnabled = true, IsAccepted = true });
            await db.SaveChangesAsync();
        }
        using var unselected = await app.LoginAsync(AccountRole.GymAdmin);
        using var foreign = await app.LoginAsync(AccountRole.GymAdmin);
        using var selected = await app.PostAsync(foreign, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        var expectedId = Guid.NewGuid();
        await ExpectAsync(anonymous.GetAsync(path), HttpStatusCode.Unauthorized);
        await ExpectAsync(AssignAsync(anonymous, path, expectedId, csrf: false), HttpStatusCode.Unauthorized);
        foreach (var user in new[] { trainer, student, platform, unselected })
        {
            await ExpectAsync(user.GetAsync(path), HttpStatusCode.Forbidden);
            await ExpectAsync(AssignAsync(user, path, expectedId), HttpStatusCode.Forbidden);
        }
        foreach (var missing in new[] { path, AdminQueue(Guid.NewGuid()) })
        {
            await ExpectAsync(foreign.GetAsync(missing + "?gymId=1"), HttpStatusCode.NotFound, "No se encontró la clase.");
            await ExpectAsync(AssignAsync(foreign, missing, expectedId), HttpStatusCode.NotFound, "No se encontró la clase.");
        }
        using var noCsrf = await AssignAsync(admin, path, expectedId, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        Assert.True(noCsrf.Headers.CacheControl?.NoStore);
        await ExpectAsync(AssignAsync(admin, path, Guid.Empty), HttpStatusCode.BadRequest, AssignmentInvalid);
        await ExpectAsync(SendAsync(admin, HttpMethod.Post, path + "/assign", new { expectedEntryId = "invalid" }), HttpStatusCode.BadRequest, "La solicitud contiene datos no válidos.");
        await AssertOccupancyAsync(admin, session.Id, 0);
        Assert.Empty((await ReadAdminQueueAsync(admin, path)).GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData("start")]
    [InlineData("business date")]
    public async Task AdminWaitlist_UsesClockAfterReadingEligibility(string boundary)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var first = await CreateSecondStudentAsync(app, coverageEnd: new DateOnly(2026, 12, boundary == "start" ? 5 : 4));
        var session = await ScheduleAsync(app, admin);
        var staff = AdminQueue(session.Id);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, Booking(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(first, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, Booking(session)), HttpStatusCode.NoContent);
        var earlier = boundary == "start" ? StartInstant.AddTicks(-1) : new DateTimeOffset(2026, 12, 4, 2, 59, 59, TimeSpan.Zero);
        app.Clock.Now = earlier;
        var firstId = EntryId(await ReadAdminQueueAsync(admin, staff), 0);
        var advance = new AdvanceAtEligibilityRead(() => app.Clock.Now = boundary == "start" ? StartInstant : earlier.AddSeconds(1));
        using var factory = WithAdminInterceptor(app, advance);
        using var intercepted = await LoginInterceptedAdminAsync(app, factory);
        await ExpectAsync(AssignAsync(intercepted, staff, firstId), HttpStatusCode.Conflict,
            boundary == "start" ? AssignmentClosed : AssignmentChanged);
        Assert.True(advance.Advanced);
        await AssertOccupancyAsync(admin, session.Id, 0);
        app.Clock.Now = earlier;
        await PositionAsync(first, QueuePath(session), 1);
        await ExpectAsync(AssignAsync(admin, staff, firstId), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AdminWaitlist_RollsBackBothWritesAndSerializesCompetingAssignment()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var waiter = await CreateSecondStudentAsync(app);
        var session = await ScheduleAsync(app, admin);
        var staff = AdminQueue(session.Id);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, Booking(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, Booking(session)), HttpStatusCode.NoContent);
        var id = EntryId(await ReadAdminQueueAsync(admin, staff), 0);
        using (var factory = WithAdminInterceptor(app, new FailAfterAssignmentSave()))
        using (var failing = await LoginInterceptedAdminAsync(app, factory))
            await ExpectAsync(AssignAsync(failing, staff, id), HttpStatusCode.InternalServerError, "Se produjo un error inesperado.");
        await AssertOccupancyAsync(admin, session.Id, 0);
        await PositionAsync(waiter, QueuePath(session), 1);
        Assert.Equal(id, EntryId(await ReadAdminQueueAsync(admin, staff), 0));

        var gate = new TransactionGate();
        using var waitFactory = WithAdminInterceptor(app, gate);
        using var waiting = await LoginInterceptedAdminAsync(app, waitFactory);
        gate.Armed = true;
        var pending = AssignAsync(waiting, staff, id);
        try
        {
            await AwaitAdminTransactionAsync(gate, pending);
            await ExpectAsync(AssignAsync(admin, staff, id), HttpStatusCode.NoContent);
        }
        finally { gate.Release.TrySetResult(); }
        await ExpectAsync(pending, HttpStatusCode.Conflict, AssignmentChanged);
        await AssertOccupancyAsync(admin, session.Id, 1);
        await ExpectAsync(waiter.GetAsync(QueuePath(session)), HttpStatusCode.NotFound, WaitlistMissing);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("cancellation")]
    public async Task AdminWaitlist_RechecksLiveAuthorityAndCancellationAtLockBoundary(string change)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var owner = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var waiter = await CreateSecondStudentAsync(app);
        var session = await ScheduleAsync(app, admin);
        var staff = AdminQueue(session.Id);
        await ExpectAsync(SendAsync(owner, HttpMethod.Post, Booking(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(waiter, HttpMethod.Post, QueuePath(session)), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(owner, HttpMethod.Delete, Booking(session)), HttpStatusCode.NoContent);
        var id = EntryId(await ReadAdminQueueAsync(admin, staff), 0);
        var gate = new TransactionGate();
        using var factory = WithAdminInterceptor(app, gate);
        using var waiting = await LoginInterceptedAdminAsync(app, factory);
        gate.Armed = true;
        var pending = AssignAsync(waiting, staff, id);
        try
        {
            await AwaitAdminTransactionAsync(gate, pending);
            if (change == "revision")
            {
                using var scope = Scope(app, out var db);
                await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == "GymAdmin")
                    .ExecuteUpdateAsync(update => update.SetProperty(m => m.Revision, Guid.NewGuid()));
            }
            else
            {
                using var cancelled = await SendAsync(admin, HttpMethod.Post, $"{Classes}/{session.Id}/cancel", revision: session.Revision);
                Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            }
        }
        finally { gate.Release.TrySetResult(); }
        var result = await pending;
        using var currentAdmin = await app.LoginAsync(AccountRole.GymAdmin);
        if (change == "revision")
        {
            await ExpectAsync(Task.FromResult(result), HttpStatusCode.Forbidden);
            await PositionAsync(waiter, QueuePath(session), 1);
            Assert.Equal(id, EntryId(await ReadAdminQueueAsync(currentAdmin, staff), 0));
        }
        else
        {
            await ExpectAsync(Task.FromResult(result), HttpStatusCode.Conflict, AssignmentClosed);
            var closed = await ReadAdminQueueAsync(currentAdmin, staff);
            Assert.Empty(closed.GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, closed.GetProperty("nextEligibleEntryId").ValueKind);
        }
        await AssertOccupancyAsync(currentAdmin, session.Id, 0);
    }

    private static string AdminQueue(Guid id) => $"{Classes}/{id}/waitlist";

    private static Task<HttpResponseMessage> AssignAsync(HttpClient admin, string path, Guid id, bool csrf = true) =>
        SendAsync(admin, HttpMethod.Post, path + "/assign", new { expectedEntryId = id }, csrf: csrf);

    private static async Task<JsonElement> ReadAdminQueueAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "hasMore", "items", "nextEligibleEntryId", "page", "pageSize" }, json.EnumerateObject().Select(p => p.Name).Order());
        foreach (var item in json.GetProperty("items").EnumerateArray())
            Assert.Equal(new[] { "entryId", "firstName", "lastName" }, item.EnumerateObject().Select(p => p.Name).Order());
        return json;
    }

    private static Guid EntryId(JsonElement page, int index) => page.GetProperty("items")[index].GetProperty("entryId").GetGuid();

    private static async Task AssertOccupancyAsync(HttpClient admin, Guid id, int count)
    {
        using var response = await admin.GetAsync($"{Classes}/{id}/occupancy");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(count, json.GetProperty("activeReservationCount").GetInt32());
    }

    private static WebApplicationFactory<Program> WithAdminInterceptor(PaymentHttpApp app, IInterceptor interceptor) =>
        app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(interceptor))));

    private static async Task<HttpClient> LoginInterceptedAdminAsync(PaymentHttpApp app, WebApplicationFactory<Program> factory)
    {
        var admin = Client(factory);
        using var login = await app.PostAsync(admin, "/api/account/login", new { email = "GymAdmin@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return admin;
    }

    private static async Task AwaitAdminTransactionAsync(TransactionGate gate, Task<HttpResponseMessage> pending)
    {
        if (await Task.WhenAny(gate.Entered.Task, pending).WaitAsync(TimeSpan.FromSeconds(10)) == pending)
        {
            using var response = await pending;
            Assert.Fail($"The assignment ended before the tenant transaction: {response.StatusCode}.");
        }
    }

    private sealed class AdvanceAtEligibilityRead(Action advance) : DbCommandInterceptor
    {
        public bool Advanced { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (!Advanced && command.CommandText.Contains("ClassWaitlistEntries", StringComparison.Ordinal) &&
                command.CommandText.Contains("Payments", StringComparison.Ordinal))
            {
                Advanced = true;
                advance();
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailAfterAssignmentSave : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<ClassWaitlistEntry>().Any(e =>
                e.Entity.ClosureReason == ClassWaitlistClosureReason.ManuallyAssigned) == true)
                throw new DbUpdateException("Fixture failure after writing the booking and the entry.");
            return ValueTask.FromResult(result);
        }
    }
}
