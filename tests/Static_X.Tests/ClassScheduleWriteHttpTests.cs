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

public sealed class ClassScheduleWriteHttpTests
{
    private const string Classes = "/api/classes";
    private const string Invalid = "Los datos de la clase no son válidos.";
    private const string TrainerUnavailable = "El entrenador no está disponible en este gimnasio.";
    private const string Overlap = "El entrenador ya tiene una clase programada en ese horario.";
    private const string Conflict = "La clase cambió o ya fue cancelada.";
    private const string Missing = "No se encontró la clase.";
    private const string Start = "2026-12-04T09:00:00-03:00";
    private const string End = "2026-12-04T10:00:00-03:00";

    [Fact]
    public async Task Writes_RequireSelectedAdministratorAndCsrf()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var anonymous = Client(app.Factory);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        await AddMembershipsAsync(app);
        using var unselected = await app.LoginAsync(AccountRole.GymAdmin);
        var path = $"{Classes}/{Guid.NewGuid()}";
        foreach (var (method, url, body) in new[]
        {
            (HttpMethod.Post, Classes, (object?)Input()), (HttpMethod.Put, path, Input()), (HttpMethod.Post, path + "/cancel", null)
        })
        {
            using var noSession = await SendAsync(anonymous, method, url, body, Guid.NewGuid(), csrf: false);
            await EmptyAsync(noSession, HttpStatusCode.Unauthorized);
            foreach (var actor in new[] { trainer, student, platform, unselected })
            {
                using var denied = await SendAsync(actor, method, url, body, Guid.NewGuid());
                await EmptyAsync(denied, HttpStatusCode.Forbidden);
            }
            using var noCsrf = await SendAsync(admin, method, url, body, Guid.NewGuid(), csrf: false);
            Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
            Assert.True(noCsrf.Headers.CacheControl?.NoStore);
        }
        using var created = await SendAsync(admin, HttpMethod.Post, Classes, Input());
        await ReceiptAsync(created, HttpStatusCode.Created);
    }

    [Fact]
    public async Task RescheduleAndCancel_RequireCurrentRevisionAndPreserveCancelledHistory()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var created = await SendAsync(admin, HttpMethod.Post, Classes, Input(name: "  Fuerza  ", room: " Sala 2 "));
        var original = await ReceiptAsync(created, HttpStatusCode.Created);
        Assert.Equal("Fuerza", original.GetProperty("name").GetString());
        Assert.Equal("Sala 2", original.GetProperty("room").GetString());
        Assert.Equal("2026-12-04T12:00:00+00:00", original.GetProperty("startsAt").GetString());
        Assert.Equal("2026-12-04T13:00:00+00:00", original.GetProperty("endsAt").GetString());
        Assert.Equal(12, original.GetProperty("capacity").GetInt32());
        Assert.False(original.GetProperty("isCancelled").GetBoolean());
        var path = PathOf(original);
        var revision = Revision(original);
        using var missing = await SendAsync(admin, HttpMethod.Put, path, Input());
        await ProblemAsync(missing, HttpStatusCode.BadRequest, Invalid);
        using var noOp = await SendAsync(admin, HttpMethod.Put, path, Input(name: "Fuerza", room: "Sala 2"), revision);
        Assert.Equal(original.GetRawText(), (await ReceiptAsync(noOp, HttpStatusCode.OK)).GetRawText());
        using var moved = await SendAsync(admin, HttpMethod.Put, path, Input(start: End, end: "2026-12-04T11:00:00-03:00", room: "  ", capacity: 20), revision);
        var updated = await ReceiptAsync(moved, HttpStatusCode.OK);
        Assert.Equal(original.GetProperty("id").GetGuid(), updated.GetProperty("id").GetGuid());
        Assert.Equal("2026-12-04T13:00:00+00:00", updated.GetProperty("startsAt").GetString());
        Assert.Equal("2026-12-04T14:00:00+00:00", updated.GetProperty("endsAt").GetString());
        Assert.Equal(JsonValueKind.Null, updated.GetProperty("room").ValueKind);
        Assert.Equal(20, updated.GetProperty("capacity").GetInt32());
        Assert.NotEqual(revision, Revision(updated));
        using var staleEdit = await SendAsync(admin, HttpMethod.Put, path, Input(), revision);
        await ProblemAsync(staleEdit, HttpStatusCode.Conflict, Conflict);
        using var staleCancel = await SendAsync(admin, HttpMethod.Post, path + "/cancel", revision: revision);
        await ProblemAsync(staleCancel, HttpStatusCode.Conflict, Conflict);
        using var missingCancel = await SendAsync(admin, HttpMethod.Post, path + "/cancel");
        await ProblemAsync(missingCancel, HttpStatusCode.BadRequest, Invalid);
        using var cancelled = await SendAsync(admin, HttpMethod.Post, path + "/cancel", revision: Revision(updated));
        var historical = await ReceiptAsync(cancelled, HttpStatusCode.OK);
        Assert.Equal(updated.GetProperty("startsAt").GetString(), historical.GetProperty("startsAt").GetString());
        Assert.Equal(updated.GetProperty("endsAt").GetString(), historical.GetProperty("endsAt").GetString());
        Assert.Equal(updated.GetProperty("capacity").GetInt32(), historical.GetProperty("capacity").GetInt32());
        Assert.True(historical.GetProperty("isCancelled").GetBoolean());
        Assert.NotEqual(Revision(updated), Revision(historical));
        using var resurrection = await SendAsync(admin, HttpMethod.Put, path, Input(), Revision(historical));
        await ProblemAsync(resurrection, HttpStatusCode.Conflict, Conflict);
        using var repeat = await SendAsync(admin, HttpMethod.Post, path + "/cancel", revision: Revision(historical));
        Assert.Equal(historical.GetRawText(), (await ReceiptAsync(repeat, HttpStatusCode.OK)).GetRawText());
    }

    [Theory]
    [InlineData("", Start, End, 12, null, "Trainer")]
    [InlineData("Class", "2026-12-04T12:00:00", End, 12, null, "Trainer")]
    [InlineData("Class", "not a date", End, 12, null, "Trainer")]
    [InlineData("Class", Start, Start, 12, null, "Trainer")]
    [InlineData("Class", End, Start, 12, null, "Trainer")]
    [InlineData("Class", Start, "2026-12-05T12:00:01Z", 12, null, "Trainer")]
    [InlineData("Class", Start, End, 0, null, "Trainer")]
    [InlineData("Class", Start, End, 10001, null, "Trainer")]
    [InlineData("Class", Start, End, 12, null, " ")]
    public async Task InvalidInput_RejectsBothWritesWithoutChangingTheSchedule(string name, string start, string end, int capacity,
        string? room, string trainerAccountId)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var invalid = Input(name, start, end, capacity, room, trainerAccountId);
        using var badCreate = await SendAsync(admin, HttpMethod.Post, Classes, invalid);
        await ProblemAsync(badCreate, HttpStatusCode.BadRequest, Invalid);
        using var created = await SendAsync(admin, HttpMethod.Post, Classes, Input());
        var original = await ReceiptAsync(created, HttpStatusCode.Created);
        using var badEdit = await SendAsync(admin, HttpMethod.Put, PathOf(original), invalid, Revision(original));
        await ProblemAsync(badEdit, HttpStatusCode.BadRequest, Invalid);
        using var noOp = await SendAsync(admin, HttpMethod.Put, PathOf(original), Input(), Revision(original));
        Assert.Equal(original.GetRawText(), (await ReceiptAsync(noOp, HttpStatusCode.OK)).GetRawText());
    }

    [Fact]
    public async Task Overlap_IsForTheSameTrainerAndGymOnly_AndIgnoresAdjacentAndCancelledClasses()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        await AddMembershipsAsync(app);
        await AddOtherTrainerAsync(app);
        using var created = await SendAsync(admin, HttpMethod.Post, Classes, Input(room: "Sala 2"));
        var first = await ReceiptAsync(created, HttpStatusCode.Created);
        using var sameRoom = await SendAsync(admin, HttpMethod.Post, Classes, Input(room: "Sala 2", trainerAccountId: "OtherTrainer"));
        var otherTrainer = await ReceiptAsync(sameRoom, HttpStatusCode.Created, "OtherTrainer");
        Assert.Equal("Sala 2", otherTrainer.GetProperty("room").GetString());
        using var rejected = await SendAsync(admin, HttpMethod.Post, Classes, Input(start: "2026-12-04T12:15:00Z"));
        await ProblemAsync(rejected, HttpStatusCode.Conflict, Overlap);
        using var adjacent = await SendAsync(admin, HttpMethod.Post, Classes, Input(start: End, end: "2026-12-04T11:00:00-03:00"));
        var second = await ReceiptAsync(adjacent, HttpStatusCode.Created);
        using var collidingEdit = await SendAsync(admin, HttpMethod.Put, PathOf(second), Input(), Revision(second));
        await ProblemAsync(collidingEdit, HttpStatusCode.Conflict, Overlap);
        using var unchanged = await SendAsync(admin, HttpMethod.Put, PathOf(second), Input(start: End, end: "2026-12-04T11:00:00-03:00"), Revision(second));
        Assert.Equal(second.GetRawText(), (await ReceiptAsync(unchanged, HttpStatusCode.OK)).GetRawText());
        using var otherGym = await app.LoginAsync(AccountRole.GymAdmin);
        using var selected = await app.PostAsync(otherGym, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        using var otherCreated = await SendAsync(otherGym, HttpMethod.Post, Classes, Input());
        await ReceiptAsync(otherCreated, HttpStatusCode.Created);
        using var hiddenEdit = await SendAsync(otherGym, HttpMethod.Put, PathOf(first), Input(), Revision(first));
        await ProblemAsync(hiddenEdit, HttpStatusCode.NotFound, Missing);
        using var hiddenCancel = await SendAsync(otherGym, HttpMethod.Post, PathOf(first) + "/cancel", revision: Revision(first));
        await ProblemAsync(hiddenCancel, HttpStatusCode.NotFound, Missing);
        using var cancelled = await SendAsync(admin, HttpMethod.Post, PathOf(first) + "/cancel", revision: Revision(first));
        await ReceiptAsync(cancelled, HttpStatusCode.OK);
        using var rebooked = await SendAsync(admin, HttpMethod.Post, Classes, Input());
        await ReceiptAsync(rebooked, HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("Student")]
    [InlineData("Foreign")]
    [InlineData("Pending")]
    [InlineData("Disabled")]
    [InlineData("Blocked")]
    public async Task TrainerMustBeEligibleInTheSelectedGym(string state)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var created = await SendAsync(admin, HttpMethod.Post, Classes, Input());
        var original = await ReceiptAsync(created, HttpStatusCode.Created);
        if (state != "Student")
        {
            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var trainer = await db.GymMemberships.SingleAsync(m => m.AccountId == "Trainer");
            if (state == "Foreign")
            {
                // The administrator is a trainer only in another gym.
                db.GymMemberships.Add(new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.Trainer, IsEnabled = true, IsAccepted = true });
            }
            else
            {
                trainer.IsAccepted = state != "Pending";
                trainer.IsEnabled = state != "Disabled";
                trainer.IsBlocked = state == "Blocked";
            }
            await db.SaveChangesAsync();
        }
        var trainerId = state switch { "Student" => "Student", "Foreign" => "GymAdmin", _ => "Trainer" };
        using var rejected = await SendAsync(admin, HttpMethod.Post, Classes, Input(trainerAccountId: trainerId));
        await ProblemAsync(rejected, HttpStatusCode.BadRequest, TrainerUnavailable);
        using var edit = await SendAsync(admin, HttpMethod.Put, PathOf(original), Input(trainerAccountId: trainerId), Revision(original));
        await ProblemAsync(edit, HttpStatusCode.BadRequest, TrainerUnavailable);
        using var cancelled = await SendAsync(admin, HttpMethod.Post, PathOf(original) + "/cancel", revision: Revision(original));
        Assert.True((await ReceiptAsync(cancelled, HttpStatusCode.OK)).GetProperty("isCancelled").GetBoolean());
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("trainer")]
    [InlineData("overlap")]
    [InlineData("revision")]
    public async Task Writes_RecheckFreshStateAtTheTransactionBoundary(string scenario)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        string? path = null;
        Guid? revision = null;
        if (scenario == "revision")
        {
            using var created = await SendAsync(admin, HttpMethod.Post, Classes, Input());
            var original = await ReceiptAsync(created, HttpStatusCode.Created);
            path = PathOf(original);
            revision = Revision(original);
        }
        var gate = new TransactionGate();
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(gate))));
        using var waiting = Client(factory);
        using var login = await app.PostAsync(waiting, "/api/account/login", new { email = "GymAdmin@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        gate.Armed = true;
        var first = SendAsync(waiting, path is null ? HttpMethod.Post : HttpMethod.Put, path ?? Classes, Input(), revision);
        try
        {
            if (await Task.WhenAny(gate.Entered.Task, first).WaitAsync(TimeSpan.FromSeconds(10)) == first)
            {
                using var premature = await first;
                Assert.Fail($"The request ended before reaching the tenant transaction: {premature.StatusCode}.");
            }
            if (scenario == "overlap")
            {
                using var winner = await SendAsync(admin, HttpMethod.Post, Classes, Input());
                await ReceiptAsync(winner, HttpStatusCode.Created);
            }
            else if (scenario == "revision")
            {
                using var winner = await SendAsync(admin, HttpMethod.Post, path + "/cancel", revision: revision);
                Assert.True((await ReceiptAsync(winner, HttpStatusCode.OK)).GetProperty("isCancelled").GetBoolean());
            }
            else
            {
                using var scope = app.Factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
                var accountId = scenario == "actor" ? "GymAdmin" : "Trainer";
                await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == accountId)
                    .ExecuteUpdateAsync(update => update.SetProperty(m => m.Revision, Guid.NewGuid())
                        .SetProperty(m => m.IsBlocked, true));
            }
        }
        finally { gate.Release.TrySetResult(); }
        using var loser = await first;
        if (scenario == "actor") await EmptyAsync(loser, HttpStatusCode.Forbidden);
        else if (scenario == "trainer") await ProblemAsync(loser, HttpStatusCode.BadRequest, TrainerUnavailable);
        else await ProblemAsync(loser, HttpStatusCode.Conflict, scenario == "revision" ? Conflict : Overlap);
    }

    private static object Input(string name = "Class", string start = Start, string end = End, int capacity = 12,
        string? room = null, string trainerAccountId = "Trainer") =>
        new { name, startsAt = start, endsAt = end, capacity, room, trainerAccountId, gymId = 99, role = "SuperAdmin", isCancelled = true };

    private static async Task AddMembershipsAsync(PaymentHttpApp app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.GymMemberships.AddRange(
            new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true },
            new GymMembership { AccountId = "Trainer", GymId = 2, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
    }

    private static async Task AddOtherTrainerAsync(PaymentHttpApp app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        var person = new IdentityAccount { Id = "OtherTrainer", UserName = "other-trainer@example.invalid", Email = "other-trainer@example.invalid", EmailConfirmed = true };
        Assert.True((await users.CreateAsync(person)).Succeeded);
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.GymMemberships.Add(new GymMembership { AccountId = person.Id, GymId = 1, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null,
        Guid? revision = null, bool csrf = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (revision is not null) request.Headers.Add("X-Class-Revision", revision.Value.ToString("N"));
        if (csrf)
        {
            var token = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
            request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString());
        }
        return await client.SendAsync(request);
    }

    private static string PathOf(JsonElement receipt) => $"{Classes}/{receipt.GetProperty("id").GetGuid()}";
    private static Guid Revision(JsonElement receipt) => receipt.GetProperty("revision").GetGuid();

    private static async Task<JsonElement> ReceiptAsync(HttpResponseMessage response, HttpStatusCode status, string trainerAccountId = "Trainer")
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var value = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "capacity", "endsAt", "id", "isCancelled", "name", "revision", "room", "startsAt", "trainerAccountId" },
            value.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(trainerAccountId, value.GetProperty("trainerAccountId").GetString());
        Assert.NotEqual(Guid.Empty, value.GetProperty("id").GetGuid());
        Assert.NotEqual(Guid.Empty, Revision(value));
        Assert.Equal(Revision(value).ToString("N"), Assert.Single(response.Headers.GetValues("X-Class-Revision")));
        return value;
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var value = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, value.GetProperty("status").GetInt32());
        Assert.Equal(title, value.GetProperty("title").GetString());
        Assert.False(value.TryGetProperty("detail", out _));
        Assert.False(response.Headers.Contains("X-Class-Revision"));
    }

    private static async Task EmptyAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Empty(await response.Content.ReadAsStringAsync());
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
