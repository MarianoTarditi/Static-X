using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassDetailHttpTests
{
    private const string Classes = "/api/classes";
    private const string Invalid = "El identificador de la clase o la paginación no son válidos.";
    private const string Missing = "No se encontró la clase.";

    [Fact]
    public async Task Occupancy_UsesOnlyUnreleasedSeatsAndNeverReadsNames_ForBothReceptionRoles()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var ids = await SeedAsync(app);
        var capture = new DetailQueries();
        using var factory = Observe(app, capture);
        foreach (var role in new[] { AccountRole.Trainer, AccountRole.GymAdmin })
        {
            using var staff = await LoginAsync(app, factory, role);
            capture.Commands.Clear();
            await AssertOccupancyAsync(staff, ids.Active, 1, 2, 0, false);
            await AssertOccupancyAsync(staff, ids.Cancelled, 10, 0, 10, true);
            Assert.Contains(capture.Commands, sql => sql.Contains("ClassBookings"));
            AssertNoRosterReads(capture);
        }
    }

    [Fact]
    public async Task Enrollees_ReturnOnlyNamesInStableBoundedPages_AndCancelledIsEmpty()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var ids = await SeedAsync(app);
        var capture = new DetailQueries();
        using var factory = Observe(app, capture);
        using var admin = await LoginAsync(app, factory, AccountRole.GymAdmin);
        capture.Commands.Clear();
        var route = $"{Classes}/{ids.Active}/enrollees";
        await AssertRosterAsync(admin, route, 1, 50, false, ("Ana", "Own"), ("Beatriz", "Segundo"));
        var rosterSql = Assert.Single(capture.Commands, sql => sql.Contains("ClassBookings"));
        Assert.Contains("\"Nombre\"", rosterSql);
        Assert.Contains("\"Apellido\"", rosterSql);
        Assert.DoesNotContain(new[] { "Email", "Phone", "PasswordHash", "Payments" }, rosterSql.Contains);
        await AssertRosterAsync(admin, route + "?page=1&pageSize=1", 1, 1, true, ("Ana", "Own"));
        await AssertRosterAsync(admin, route + "?page=2&pageSize=1", 2, 1, false, ("Beatriz", "Segundo"));
        await AssertRosterAsync(admin, route + "?page=100000&pageSize=100", 100000, 100, false);
        await AssertRosterAsync(admin, $"{Classes}/{ids.Cancelled}/enrollees", 1, 50, false);
        await AssertOccupancyAsync(admin, ids.Active, 1, 2, 0, false);
    }

    [Fact]
    public async Task Details_DoNotWidenAgendaOrRosterAccess_AndRequireSelectedLiveAuthority()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var ids = await SeedAsync(app);
        var capture = new DetailQueries();
        using var factory = Observe(app, capture);
        using var anonymous = CreateClient(factory);
        using var trainer = await LoginAsync(app, factory, AccountRole.Trainer);
        using var admin = await LoginAsync(app, factory, AccountRole.GymAdmin);
        using var student = await LoginAsync(app, factory, AccountRole.Student);
        using var platform = await LoginAsync(app, factory, AccountRole.SuperAdmin);
        using var unselected = await LoginAsync(app, factory, AccountRole.Trainer, select: false);
        capture.Commands.Clear();
        foreach (var path in new[] { $"{Classes}/{ids.Active}/occupancy", $"{Classes}/{ids.Active}/enrollees" })
        {
            await AssertErrorAsync(anonymous, path, HttpStatusCode.Unauthorized);
            foreach (var denied in new[] { student, platform, unselected })
                await AssertErrorAsync(denied, path + "?gymId=1&role=GymAdmin", HttpStatusCode.Forbidden);
        }
        await AssertErrorAsync(trainer, $"{Classes}/{ids.Active}/enrollees?role=GymAdmin", HttpStatusCode.Forbidden);
        await AssertErrorAsync(trainer, Classes + "?from=2026-12-04T00:00:00Z&to=2026-12-05T00:00:00Z", HttpStatusCode.Forbidden);
        AssertNoRosterReads(capture);
        Assert.DoesNotContain(capture.Commands, sql => sql.Contains("GymClassSessions") || sql.Contains("ClassBookings"));
        await ChangeStateAsync(app);
        capture.Commands.Clear();
        await AssertErrorAsync(admin, $"{Classes}/{ids.Active}/enrollees", HttpStatusCode.Unauthorized);
        await AssertErrorAsync(trainer, $"{Classes}/{ids.Active}/occupancy", HttpStatusCode.Unauthorized);
        Assert.DoesNotContain(capture.Commands, sql => sql.Contains("GymClassSessions") || sql.Contains("ClassBookings"));
    }

    [Fact]
    public async Task Details_EquateForeignAndMissingClasses_AndRejectInvalidArgumentsWithoutChangingResults()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var ids = await SeedAsync(app);
        var capture = new DetailQueries();
        using var factory = Observe(app, capture);
        using var admin = await LoginAsync(app, factory, AccountRole.GymAdmin);
        var missingId = Guid.NewGuid();
        foreach (var detail in new[] { "occupancy", "enrollees" })
        {
            capture.Commands.Clear();
            await AssertErrorAsync(admin, $"{Classes}/{ids.Foreign}/{detail}?gymId=2", HttpStatusCode.NotFound, Missing);
            Assert.Equal(1, capture.TargetGym);
            Assert.Contains(capture.Commands, sql => sql.Contains("GymClassSessions") && sql.Contains("\"GymId\" = @"));
            await AssertErrorAsync(admin, $"{Classes}/{missingId}/{detail}", HttpStatusCode.NotFound, Missing);
            foreach (var invalid in new[] { "not-a-uuid", Guid.Empty.ToString() })
                await AssertErrorAsync(admin, $"{Classes}/{invalid}/{detail}", HttpStatusCode.BadRequest, Invalid);
        }
        var route = $"{Classes}/{ids.Active}/enrollees";
        foreach (var query in new[] { "page=0", "page=100001", "pageSize=0", "pageSize=101", "page=not-a-number", "page=", "page=1&page=2" })
            await AssertErrorAsync(admin, route + "?" + query, HttpStatusCode.BadRequest, Invalid);
        await AssertRosterAsync(admin, route, 1, 50, false, ("Ana", "Own"), ("Beatriz", "Segundo"));
    }

    [Theory]
    [InlineData("revision", "occupancy")]
    [InlineData("role", "occupancy")]
    [InlineData("gym", "occupancy")]
    [InlineData("revision", "enrollees")]
    [InlineData("role", "enrollees")]
    [InlineData("gym", "enrollees")]
    public async Task Details_RecheckSelectedAuthorityAfterCookieValidation(string change, string detail)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var ids = await SeedAsync(app);
        var capture = new DetailQueries();
        using var factory = Observe(app, capture);
        using var admin = await LoginAsync(app, factory, AccountRole.GymAdmin);
        // Change persisted authority immediately before the detail query, after cookie validation.
        capture.Change = change;
        await AssertErrorAsync(admin, $"{Classes}/{ids.Active}/{detail}", HttpStatusCode.Forbidden);
        Assert.Equal(1, capture.AffectedAuthorityRows);
    }

    private static async Task AssertOccupancyAsync(HttpClient client, Guid id, int capacity, int count, int available, bool cancelled)
    {
        var json = await GetAsync(client, $"{Classes}/{id}/occupancy");
        Assert.Equal(new[] { "activeReservationCount", "availableSeats", "capacity", "isCancelled" }, Keys(json));
        Assert.Equal(capacity, json.GetProperty("capacity").GetInt32());
        Assert.Equal(count, json.GetProperty("activeReservationCount").GetInt32());
        Assert.Equal(available, json.GetProperty("availableSeats").GetInt32());
        Assert.Equal(cancelled, json.GetProperty("isCancelled").GetBoolean());
    }

    private static async Task AssertRosterAsync(HttpClient client, string path, int page, int pageSize, bool more,
        params (string? First, string? Last)[] expected)
    {
        var json = await GetAsync(client, path);
        Assert.Equal(new[] { "hasMore", "items", "page", "pageSize" }, Keys(json));
        Assert.Equal(page, json.GetProperty("page").GetInt32());
        Assert.Equal(pageSize, json.GetProperty("pageSize").GetInt32());
        Assert.Equal(more, json.GetProperty("hasMore").GetBoolean());
        Assert.Equal(expected, json.GetProperty("items").EnumerateArray().Select(item =>
        {
            Assert.Equal(new[] { "firstName", "lastName" }, Keys(item));
            return (item.GetProperty("firstName").GetString(), item.GetProperty("lastName").GetString());
        }).ToArray());
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("X-Class-Revision"));
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task AssertErrorAsync(HttpClient client, string path, HttpStatusCode status, string? title = null)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("X-Class-Revision"));
        if (title is null) Assert.Empty(await response.Content.ReadAsStringAsync());
        else
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((int)status, json.GetProperty("status").GetInt32());
            Assert.Equal(title, json.GetProperty("title").GetString());
            Assert.All(Keys(json), key => Assert.Contains(key, new[] { "status", "title", "type", "traceId" }));
        }
    }

    private static string[] Keys(JsonElement json) => json.EnumerateObject().Select(p => p.Name).Order().ToArray();

    private static void AssertNoRosterReads(DetailQueries capture) => Assert.DoesNotContain(capture.Commands,
        sql => new[] { "Alumnos", "Nombre", "Apellido", "FirstName", "LastName", "StudentId", "Payments" }.Any(sql.Contains));

    private static WebApplicationFactory<Program> Observe(PaymentHttpApp app, DetailQueries capture) =>
        app.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(capture))));

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpClient> LoginAsync(PaymentHttpApp app, WebApplicationFactory<Program> factory, AccountRole role, bool select = true)
    {
        var client = CreateClient(factory);
        using var login = await app.PostAsync(client, "/api/account/login", new { email = role + "@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        if (select && role == AccountRole.Trainer)
        {
            using var selected = await app.PostAsync(client, "/api/account/memberships/select", new { gymId = 1 });
            Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        }
        return client;
    }

    private static async Task<(Guid Active, Guid Cancelled, Guid Foreign)> SeedAsync(PaymentHttpApp app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "Trainer", Role = AccountRole.Trainer, IsEnabled = true, IsAccepted = true });
        db.Alumnos.AddRange(
            new Student { Id = 3, GymId = 1, FirstName = "Beatriz", LastName = "Segundo", Email = "second@example.invalid" },
            new Student { Id = 4, GymId = 1, FirstName = "Reserva", LastName = "Liberada", Email = "released@example.invalid" });
        var active = Session(1, 1, false);
        var cancelled = Session(1, 10, true);
        var foreign = Session(2, 5, false);
        db.GymClassSessions.AddRange(active, cancelled, foreign);
        db.ClassBookings.AddRange(Booking(active, 3), Booking(active, 1), Booking(active, 4, released: true),
            Booking(cancelled, 1), Booking(foreign, 2));
        await db.SaveChangesAsync();
        return (active.Id, cancelled.Id, foreign.Id);

        GymClassSession Session(int gymId, int capacity, bool cancelled) => new()
        {
            Id = Guid.NewGuid(), GymId = gymId, Name = "Fuerza", TrainerAccountId = "Trainer", Capacity = capacity,
            IsCancelled = cancelled, Revision = Guid.NewGuid(), StartsAt = app.Clock.Now.AddDays(1), EndsAt = app.Clock.Now.AddDays(1).AddHours(1)
        };
        ClassBooking Booking(GymClassSession session, int student, bool released = false) => new()
        {
            Id = Guid.NewGuid(), GymId = session.GymId, ClassId = session.Id, StudentId = student,
            ReservedAt = app.Clock.Now, ReleasedAt = released ? app.Clock.Now : null
        };
    }

    private static async Task ChangeStateAsync(PaymentHttpApp app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        (await db.GymMemberships.SingleAsync(m => m.AccountId == "GymAdmin")).Revision = Guid.NewGuid();
        (await db.Gimnasios.SingleAsync(g => g.Id == 1)).IsEnabled = false;
        await db.SaveChangesAsync();
    }

    private sealed class DetailQueries : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public string? Change { get; set; }
        public int AffectedAuthorityRows { get; private set; }
        public int? TargetGym { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            if (command.CommandText.Contains("GymClassSessions"))
            {
                TargetGym = command.Parameters.Cast<DbParameter>()
                    .FirstOrDefault(p => p.ParameterName.Contains("gymId", StringComparison.OrdinalIgnoreCase))?.Value as int?;
                if (Change is not null)
                {
                    await using var update = command.Connection!.CreateCommand();
                    update.CommandText = Change switch
                    {
                        "revision" => "UPDATE GymMemberships SET Revision = '00000000-0000-0000-0000-000000000001' WHERE GymId = 1 AND AccountId = 'GymAdmin'",
                        "role" => "UPDATE GymMemberships SET Role = 'Trainer' WHERE GymId = 1 AND AccountId = 'GymAdmin'",
                        "gym" => "UPDATE Gimnasios SET IsEnabled = 0 WHERE Id = 1",
                        _ => throw new InvalidOperationException("Unknown authority fixture change.")
                    };
                    Change = null;
                    AffectedAuthorityRows = await update.ExecuteNonQueryAsync(cancellationToken);
                }
            }
            return result;
        }
    }
}
