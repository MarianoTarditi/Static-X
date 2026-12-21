using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Students;
using BLL.Services.Interfaces;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class StudentRoutineHttpTests
{
    private const string TrainerPath = "/api/students/1/routines";
    private const string StudentPath = "/api/student/me/routines";

    [Fact]
    public async Task DailyProgress_PersistsAcrossSessionsAndSeparatesDatesRevisionsAndRoutines()
    {
        await using var app = await CreateAssignedAppAsync();
        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var payment = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        var id = await CreateAsync(trainer, Publication("Día A"));
        var other = await CreateAsync(trainer, Publication("Día B"));
        var revision = (await ReadAsync(student, $"{StudentPath}/{id}")).GetProperty("revision").GetGuid();
        var otherRevision = (await ReadAsync(student, $"{StudentPath}/{other}")).GetProperty("revision").GetGuid();
        var progress = $"{StudentPath}/{id}/{revision}/progress";
        var mark = new { businessDate = "2026-11-15", completed = true };

        using var csrfMissing = await student.PutAsJsonAsync(progress + "/0/0", mark);
        Assert.Equal(HttpStatusCode.BadRequest, csrfMissing.StatusCode);
        using var trainerRead = await trainer.GetAsync(progress);
        Assert.Equal(HttpStatusCode.Forbidden, trainerRead.StatusCode);
        using var missing = await SendAsync(student, HttpMethod.Put, progress + "/0/42", mark);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        // A revision of one routine never addresses another routine's progress.
        using var crossed = await SendAsync(student, HttpMethod.Put, $"{StudentPath}/{other}/{revision}/progress/0/0", mark);
        Assert.Equal(HttpStatusCode.Conflict, crossed.StatusCode);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var marked = await SendAsync(student, HttpMethod.Put, progress + "/0/0", mark);
            Assert.Equal(HttpStatusCode.NoContent, marked.StatusCode);
        }
        Assert.Empty((await student.GetFromJsonAsync<JsonElement>($"{StudentPath}/{other}/{otherRevision}/progress"))
            .GetProperty("completedByDay").EnumerateObject());

        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 2, 59, 59, TimeSpan.Zero);
        using var anotherSession = await app.LoginAsync(AccountRole.Student);
        var saved = await anotherSession.GetFromJsonAsync<JsonElement>(progress);
        Assert.Equal("2026-11-15", saved.GetProperty("businessDate").GetString());
        Assert.Equal(0, Assert.Single(saved.GetProperty("completedByDay").GetProperty("0").EnumerateArray()).GetInt32());

        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        saved = await anotherSession.GetFromJsonAsync<JsonElement>(progress);
        Assert.Equal("2026-11-16", saved.GetProperty("businessDate").GetString());
        Assert.Empty(saved.GetProperty("completedByDay").EnumerateObject());
        using var staleDate = await SendAsync(student, HttpMethod.Put, progress + "/0/0", mark with { completed = false });
        Assert.Equal(HttpStatusCode.Conflict, staleDate.StatusCode);
        var today = mark with { businessDate = "2026-11-16" };
        using var markedToday = await SendAsync(student, HttpMethod.Put, progress + "/0/0", today);
        Assert.Equal(HttpStatusCode.NoContent, markedToday.StatusCode);
        using var cleared = await SendAsync(student, HttpMethod.Put, progress + "/0/0", today with { completed = false });
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Empty((await student.GetFromJsonAsync<JsonElement>(progress)).GetProperty("completedByDay").EnumerateObject());
        using var markedAgain = await SendAsync(student, HttpMethod.Put, progress + "/0/0", today);
        Assert.Equal(HttpStatusCode.NoContent, markedAgain.StatusCode);

        using var replacement = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Día A", revision, "Row"));
        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
        using var staleRoutine = await SendAsync(student, HttpMethod.Put, progress + "/0/0", today);
        Assert.Equal(HttpStatusCode.Conflict, staleRoutine.StatusCode);
        var newRevision = (await ReadAsync(student, $"{StudentPath}/{id}")).GetProperty("revision").GetGuid();
        Assert.Empty((await student.GetFromJsonAsync<JsonElement>($"{StudentPath}/{id}/{newRevision}/progress"))
            .GetProperty("completedByDay").EnumerateObject());
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.Equal(new[] { new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 16) },
                await db.Set<StudentExerciseCompletion>().Where(c => c.StudentId == 1 && c.RoutineId == id && c.RoutineRevision == revision)
                    .OrderBy(c => c.BusinessDate).Select(c => c.BusinessDate).ToArrayAsync());
        }

        // Deleting the routine removes its progress history but keeps the other routine intact.
        using var deleted = await SendAsync(trainer, HttpMethod.Delete, $"{TrainerPath}/{id}", null);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.False(await db.Set<StudentExerciseCompletion>().AnyAsync(c => c.RoutineId == id));
            Assert.Equal(other, (await db.StudentRoutines.SingleAsync()).Id);
        }
    }

    [Fact]
    public async Task MultipleRoutines_CreateListReadRenameAndDelete_WithCaseInsensitiveUniqueNames()
    {
        await using var app = await CreateAssignedAppAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        Assert.Empty((await trainer.GetFromJsonAsync<JsonElement>(TrainerPath)).GetProperty("routines").EnumerateArray());

        using var first = await SendAsync(trainer, HttpMethod.Post, TrainerPath, Publication("  Fuerza – Día B  "));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var b = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Fuerza – Día B", b.GetProperty("name").GetString());
        Assert.EndsWith($"{TrainerPath}/{b.GetProperty("id").GetInt32()}", first.Headers.Location!.ToString());
        var a = await CreateAsync(trainer, new
        {
            name = "Fuerza – Día A",
            days = new[] { new { exercises = new[] { Exercise("Squat"), Exercise("Press") } }, new { exercises = new[] { Exercise("Row") } } }
        });

        var list = (await trainer.GetFromJsonAsync<JsonElement>(TrainerPath)).GetProperty("routines").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Fuerza – Día A", "Fuerza – Día B" }, list.Select(r => r.GetProperty("name").GetString()));
        Assert.Equal((a, 2, 3), (list[0].GetProperty("id").GetInt32(), list[0].GetProperty("dayCount").GetInt32(), list[0].GetProperty("exerciseCount").GetInt32()));
        Assert.Equal(new[] { "Squat", "Press" }, Names((await ReadAsync(trainer, $"{TrainerPath}/{a}")).GetProperty("days")[0]));

        foreach (var taken in new[] { "fuerza – día a", "FUERZA – DÍA B" })
        {
            using var duplicate = await SendAsync(trainer, HttpMethod.Post, TrainerPath, Publication(taken));
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            Assert.Equal("El alumno ya tiene otra rutina con ese nombre.", (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        }
        var aRevision = (await ReadAsync(trainer, $"{TrainerPath}/{a}")).GetProperty("revision").GetGuid();
        using var renameTaken = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{a}", Publication("fuerza – día b", aRevision));
        Assert.Equal(HttpStatusCode.Conflict, renameTaken.StatusCode);
        using var renameSelf = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{a}", Publication("FUERZA – DÍA A", aRevision));
        Assert.Equal(HttpStatusCode.OK, renameSelf.StatusCode);

        foreach (var name in new[] { "", "   ", new string('n', 101) })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(trainer, HttpMethod.Post, TrainerPath, Publication(name))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(trainer, HttpMethod.Post, TrainerPath,
            new { days = new[] { new { exercises = new[] { Exercise("Row") } } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(trainer, HttpMethod.Post, TrainerPath, Publication(new string('n', 100)))).StatusCode);

        // Another student of the same gym may reuse a name; routine IDs never cross students.
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Other", LastName = "Profile", Email = "other@example.invalid" });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(trainer, HttpMethod.Post, "/api/students/3/routines", Publication("Fuerza – Día A"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await trainer.GetAsync($"/api/students/3/routines/{a}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(trainer, HttpMethod.Delete, $"/api/students/3/routines/{a}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(trainer, HttpMethod.Put, $"/api/students/3/routines/{a}", Publication("X", aRevision))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(trainer, HttpMethod.Delete, $"{TrainerPath}/{a}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(trainer, HttpMethod.Delete, $"{TrainerPath}/{a}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await trainer.GetAsync($"{TrainerPath}/{a}")).StatusCode);
        Assert.Equal(2, (await trainer.GetFromJsonAsync<JsonElement>(TrainerPath)).GetProperty("routines").GetArrayLength());
        Assert.Equal(1, (await trainer.GetFromJsonAsync<JsonElement>("/api/students/3/routines")).GetProperty("routines").GetArrayLength());
    }

    [Fact]
    public async Task RoutineReview_IncludesUnassignedGymStudentsWithoutExpiringThePublishedRoutine()
    {
        await using var app = await CreateAssignedAppAsync();
        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var payment = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Unassigned", LastName = "Student", Email = "UNASSIGNED@EXAMPLE.INVALID", IsActive = true });
        db.StudentRoutines.AddRange(new StudentRoutine { StudentId = 2, Name = "Rutina", Revision = Guid.NewGuid(), ReviewOn = new DateOnly(2026, 11, 15) },
            new StudentRoutine { StudentId = 3, Name = "Rutina", Revision = Guid.NewGuid(), ReviewOn = new DateOnly(2026, 11, 15) });
        await db.SaveChangesAsync();

        const string duePath = "/api/students/roster?routineReviewDue=true";
        async Task<int> DueCountAsync() => (await trainer.GetFromJsonAsync<JsonElement>(duePath)).GetProperty("totalCount").GetInt32();
        object WithDate(Guid? expectedRevision, string reviewOn) => new
        {
            name = "Rutina", expectedRevision, reviewOn, days = new[] { new { exercises = new[] { Exercise("Squat") } } }
        };

        var id = await CreateAsync(trainer, WithDate(null, "2026-11-16"));
        Assert.Equal(1, await DueCountAsync()); // The unassigned same-gym ficha is due too.
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 2, 59, 59, TimeSpan.Zero);
        Assert.Equal(1, await DueCountAsync());
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        var roster = await trainer.GetFromJsonAsync<JsonElement>(duePath);
        Assert.Equal(2, roster.GetProperty("totalCount").GetInt32());
        Assert.Equal(new[] { 1, 3 }, roster.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).OrderBy(x => x));
        var routine = await ReadAsync(student, $"{StudentPath}/{id}");
        Assert.Equal("2026-11-16", routine.GetProperty("reviewOn").GetString());
        Assert.Equal("Squat", routine.GetProperty("days")[0].GetProperty("exercises")[0].GetProperty("name").GetString());

        using var renewed = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", WithDate(routine.GetProperty("revision").GetGuid(), "2026-11-30"));
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Equal(1, await DueCountAsync());
        Assert.Equal("2026-11-30", (await ReadAsync(student, $"{StudentPath}/{id}")).GetProperty("reviewOn").GetString());
        var revision = (await ReadAsync(trainer, $"{TrainerPath}/{id}")).GetProperty("revision").GetGuid();
        using var cleared = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Rutina", revision));
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.False((await ReadAsync(student, $"{StudentPath}/{id}")).TryGetProperty("reviewOn", out _));
        Assert.Equal(1, await DueCountAsync());
    }

    [Fact]
    public async Task Publish_DurationOnlyAndLegacyRepetitions_RoundTripInOrderForBothRoles()
    {
        await using var app = await CreateAssignedAppAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        var confirmation = await app.ConfirmationAsync(trainer);
        using var payment = await app.PostAsync(trainer, "/api/payments/students/1", confirmation);
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        using var response = await SendAsync(trainer, HttpMethod.Post, TrainerPath, new
        {
            name = "Rutina",
            days = new[]
            {
                new { exercises = new object[] { new { name = "Plank", sets = 3, durationSeconds = 45, restSeconds = 20 }, Exercise("Row") } },
                new { exercises = new object[] { new { name = "Carry", sets = 1, repetitions = (int?)null, durationSeconds = 1 } } }
            }
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var published = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = published.GetProperty("id").GetInt32();
        foreach (var routine in new[] { published, await ReadAsync(trainer, $"{TrainerPath}/{id}"), await ReadAsync(student, $"{StudentPath}/{id}") })
        {
            Assert.Equal(published.GetProperty("revision").GetGuid(), routine.GetProperty("revision").GetGuid());
            Assert.Equal(new[] { "Plank", "Row" }, Names(routine.GetProperty("days")[0]));
            Assert.Equal("Carry", Assert.Single(Names(routine.GetProperty("days")[1])));
            var timed = routine.GetProperty("days")[0].GetProperty("exercises")[0];
            Assert.Equal(JsonValueKind.Null, timed.GetProperty("repetitions").ValueKind);
            Assert.Equal(45, timed.GetProperty("durationSeconds").GetInt32());
            Assert.Equal(3, timed.GetProperty("sets").GetInt32());
            Assert.Equal(20, timed.GetProperty("restSeconds").GetInt32());
            var legacy = routine.GetProperty("days")[0].GetProperty("exercises")[1];
            Assert.Equal(8, legacy.GetProperty("repetitions").GetInt32());
            Assert.Equal(JsonValueKind.Null, legacy.GetProperty("durationSeconds").ValueKind);
            Assert.Equal(1, routine.GetProperty("days")[1].GetProperty("exercises")[0].GetProperty("durationSeconds").GetInt32());
        }
        using var replacement = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Rutina", published.GetProperty("revision").GetGuid()));
        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
        var replaced = await ReadAsync(student, $"{StudentPath}/{id}");
        Assert.NotEqual(published.GetProperty("revision").GetGuid(), replaced.GetProperty("revision").GetGuid());
        var remaining = Assert.Single(Assert.Single(replaced.GetProperty("days").EnumerateArray()).GetProperty("exercises").EnumerateArray());
        Assert.Equal("Squat", remaining.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(8, 45)]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(null, 0)]
    [InlineData(null, -1)]
    [InlineData(0, 45)]
    [InlineData(8, 0)]
    public async Task Replace_InvalidExerciseTarget_DoesNotReplaceRoutine(int? repetitions, int? durationSeconds)
    {
        await using var app = await CreateAssignedAppAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var id = await CreateAsync(trainer, Publication("Rutina"));
        var original = await ReadAsync(trainer, $"{TrainerPath}/{id}");
        var invalidBody = new
        {
            name = "Rutina",
            expectedRevision = original.GetProperty("revision").GetGuid(),
            days = new[] { new { exercises = new[] { new { name = "Plank", sets = 3, repetitions, durationSeconds } } } }
        };
        using var scope = app.Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRoutineService>();
        var request = JsonSerializer.Deserialize<PublishRoutineRequest>(JsonSerializer.Serialize(invalidBody),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAsync(1, AccountRole.Trainer, "Trainer", 1, id, request, default));
        using var invalid = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", invalidBody);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        if (repetitions > 0 && durationSeconds > 0)
        {
            var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("La solicitud contiene datos no válidos.", problem.GetProperty("title").GetString());
            var error = Assert.Single(problem.GetProperty("errors").EnumerateObject());
            Assert.Equal("request", error.Name);
            Assert.Equal("El contenido de la rutina no es válido.", Assert.Single(error.Value.EnumerateArray()).GetString());
        }
        Assert.Equal(original.GetRawText(), (await ReadAsync(trainer, $"{TrainerPath}/{id}")).GetRawText());
    }

    [Fact]
    public async Task Replace_OnlyAtCurrentRevision_WithoutChangingProfile()
    {
        await using var app = await CreateAssignedAppAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var id = await CreateAsync(trainer, Publication("Rutina"));
        var original = await ReadAsync(trainer, $"{TrainerPath}/{id}");
        var revision = original.GetProperty("revision").GetGuid();
        Assert.NotEqual(Guid.Empty, revision);

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Rutina"))).StatusCode);
        var replacement = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Rutina", revision, "Row"));
        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
        var current = await replacement.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, current.GetProperty("id").GetInt32());
        Assert.NotEqual(revision, current.GetProperty("revision").GetGuid());
        Assert.Equal("Row", Assert.Single(Names(Assert.Single(current.GetProperty("days").EnumerateArray()))));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Rutina", revision))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}",
            new { name = "Rutina", expectedRevision = current.GetProperty("revision").GetGuid(), days = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id + 100}", Publication("Rutina", revision))).StatusCode);
        Assert.Equal(current.GetRawText(), (await ReadAsync(trainer, $"{TrainerPath}/{id}")).GetRawText());

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Equal(2, await db.Alumnos.CountAsync());
        var profile = await db.Alumnos.SingleAsync(s => s.Id == 1);
        Assert.Equal("Own", profile.LastName);
        Assert.Equal("Student", profile.AccountId);
    }

    [Theory]
    [InlineData("omitted")]
    [InlineData("null")]
    [InlineData("blank")]
    public async Task Replace_ClearsPreviouslySavedOptionalMetadataButKeepsName(string mode)
    {
        await using var app = await CreateAssignedAppAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var id = await CreateAsync(trainer, MetadataPublication(null, "  Strength block  ", "  Warm up first.  ", "  Day  ", "\tDay notes "));
        var original = await ReadAsync(trainer, $"{TrainerPath}/{id}");
        Assert.Equal("Strength block", original.GetProperty("name").GetString());
        Assert.Equal("Warm up first.", original.GetProperty("instructions").GetString());
        AssertDay(original.GetProperty("days")[0], "Day", "Day notes", "Squat");
        var revision = original.GetProperty("revision").GetGuid();
        var blank = mode == "blank" ? " \t\n " : null;
        using var replacement = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", mode == "omitted"
            ? Publication("Strength block", revision) : MetadataPublication(revision, "Strength block", blank, blank, blank));
        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
        var saved = await ReadAsync(trainer, $"{TrainerPath}/{id}");
        Assert.Equal("Strength block", saved.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("instructions").ValueKind);
        var day = Assert.Single(saved.GetProperty("days").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, day.GetProperty("name").ValueKind);
        Assert.Equal(JsonValueKind.Null, day.GetProperty("instructions").ValueKind);
    }

    [Theory]
    [InlineData("name", 101)]
    [InlineData("instructions", 2001)]
    [InlineData("days[0].name", 201)]
    [InlineData("days[0].instructions", 2001)]
    public async Task Replace_AcceptsExactMetadataLimitsButRejectsOverflowWithoutReplacing(string field, int rejectedLength)
    {
        await using var app = await CreateAssignedAppAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var name = new string('r', 100);
        var label = new string('n', 200);
        var instructions = new string('i', 2000);
        var id = await CreateAsync(trainer, MetadataPublication(null, name, instructions, label, instructions));
        var revision = (await ReadAsync(trainer, $"{TrainerPath}/{id}")).GetProperty("revision").GetGuid();
        var overflow = new string('x', rejectedLength);
        using var invalid = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", MetadataPublication(revision,
            field == "name" ? overflow : name, field == "instructions" ? overflow : instructions,
            field == "days[0].name" ? overflow : label, field == "days[0].instructions" ? overflow : instructions));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var saved = await ReadAsync(trainer, $"{TrainerPath}/{id}");
        Assert.Equal(revision, saved.GetProperty("revision").GetGuid());
        Assert.Equal(name, saved.GetProperty("name").GetString());
        AssertDay(Assert.Single(saved.GetProperty("days").EnumerateArray()), label, instructions, "Squat");
    }

    [Fact]
    public async Task Student_RequiresLiveCoverageAndReadsOnlyLinkedRoutinesInSavedOrder()
    {
        await using var app = await CreateAssignedAppAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(StudentPath)).StatusCode);
        var confirmation = await app.ConfirmationAsync(trainer);
        Assert.Equal(HttpStatusCode.Created, (await app.PostAsync(trainer, "/api/payments/students/1", confirmation)).StatusCode);
        Assert.Empty((await student.GetFromJsonAsync<JsonElement>(StudentPath)).GetProperty("routines").EnumerateArray());

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Other", LastName = "Profile", Email = "other@example.invalid" });
            db.Add(new StudentTrainerAssignment { GymId = 1, StudentId = 3, TrainerAccountId = "Trainer" });
            await db.SaveChangesAsync();
        }
        using var foreignCreated = await SendAsync(trainer, HttpMethod.Post, "/api/students/3/routines", Publication("Ajena", null, "Other"));
        var foreign = (await foreignCreated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var own = await CreateAsync(trainer, new
        {
            name = "Propia",
            days = new[] { new { exercises = new[] { Exercise("Squat"), Exercise("Press") } }, new { exercises = new[] { Exercise("Carry") } } }
        });

        var list = (await student.GetFromJsonAsync<JsonElement>(StudentPath + "?studentId=3&gymId=2")).GetProperty("routines");
        Assert.Equal(own, Assert.Single(list.EnumerateArray()).GetProperty("id").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"{StudentPath}/{foreign}")).StatusCode);
        var routine = await ReadAsync(student, $"{StudentPath}/{own}?studentId=3&gymId=2");
        Assert.Collection(routine.GetProperty("days").EnumerateArray(),
            day => Assert.Equal(new[] { "Squat", "Press" }, Names(day)),
            day => Assert.Equal(new[] { "Carry" }, Names(day)));
        var exercise = routine.GetProperty("days")[0].GetProperty("exercises")[0];
        Assert.Equal(3, exercise.GetProperty("sets").GetInt32());
        Assert.Equal(8, exercise.GetProperty("repetitions").GetInt32());
        Assert.Equal(60, exercise.GetProperty("restSeconds").GetInt32());
        Assert.Equal("Controlled", exercise.GetProperty("notes").GetString());

        app.Clock.Now = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(StudentPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync($"{StudentPath}/{own}")).StatusCode);
        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync(StudentPath)).StatusCode);

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.Alumnos.Where(s => s.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.AccountId, (string?)null));
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(StudentPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync($"{StudentPath}/{own}")).StatusCode);
    }

    [Fact]
    public async Task Routes_EnforceAuthenticationRoleTenantAndGlobalCsrf()
    {
        await using var app = await CreateAssignedAppAsync();
        using var anonymous = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(TrainerPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(StudentPath)).StatusCode);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var global = await app.LoginAsync(AccountRole.SuperAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        var id = await CreateAsync(trainer, Publication("Rutina"));
        foreach (var other in new[] { global, student })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(TrainerPath)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"{TrainerPath}/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(other, HttpMethod.Post, TrainerPath, Publication("Otra"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(other, HttpMethod.Delete, $"{TrainerPath}/{id}", null)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await trainer.GetAsync(StudentPath)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await trainer.PostAsJsonAsync(TrainerPath, Publication("Otra"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await trainer.DeleteAsync($"{TrainerPath}/{id}")).StatusCode);
        foreach (var studentId in new[] { 2, 999 })
        {
            var path = $"/api/students/{studentId}/routines";
            Assert.Equal(HttpStatusCode.NotFound, (await trainer.GetAsync(path + "?gymId=2")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(trainer, HttpMethod.Post, path, Publication("Rutina"))).StatusCode);
        }
        using var scope = app.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.Where(u => u.Id == "Trainer")
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsEnabled, false));
        Assert.Equal(HttpStatusCode.Unauthorized, (await trainer.GetAsync(TrainerPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await trainer.PostAsJsonAsync(TrainerPath, Publication("Otra"))).StatusCode);
    }

    [Fact]
    public async Task GymAdmin_CreatesReadsReplacesAndDeletesOwnGymRoutines_ButNeverAnotherGym()
    {
        await using var app = await CreateAssignedAppAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);

        var id = await CreateAsync(admin, Publication("Rutina", null, "Admin squat"));
        var first = await ReadAsync(admin, $"{TrainerPath}/{id}");
        Assert.Equal("Admin squat", Names(first.GetProperty("days")[0]).First());

        // Trainer sees and can replace the routine the GymAdmin published; the revision protects both.
        var trainerView = await ReadAsync(trainer, $"{TrainerPath}/{id}");
        Assert.Equal(first.GetProperty("revision").GetGuid(), trainerView.GetProperty("revision").GetGuid());
        using var replaced = await SendAsync(admin, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Rutina", first.GetProperty("revision").GetGuid(), "Admin deadlift"));
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        using var stale = await SendAsync(trainer, HttpMethod.Put, $"{TrainerPath}/{id}", Publication("Rutina", first.GetProperty("revision").GetGuid()));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        foreach (var studentId in new[] { 2, 999 })
        {
            var path = $"/api/students/{studentId}/routines";
            Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(path + "?gymId=2")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, HttpMethod.Post, path, Publication("Rutina"))).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(admin, HttpMethod.Delete, $"{TrainerPath}/{id}", null)).StatusCode);
    }

    [Theory]
    [InlineData("{\"name\":\"Rutina\",\"days\":[]}")]
    [InlineData("{\"name\":\"Rutina\",\"days\":[{\"exercises\":[]}]}")]
    [InlineData("{\"name\":\"Rutina\",\"days\":[{\"exercises\":[null]}]}")]
    [InlineData("{\"name\":\"Rutina\",\"days\":[{\"exercises\":[{\"name\":\" \",\"sets\":1,\"repetitions\":1}]}]}")]
    [InlineData("{\"name\":\"Rutina\",\"days\":[{\"exercises\":[{\"name\":\"Row\",\"sets\":0,\"repetitions\":1}]}]}")]
    [InlineData("{\"name\":\"Rutina\",\"days\":[{\"exercises\":[{\"name\":\"Row\",\"sets\":1,\"repetitions\":-1}]}]}")]
    [InlineData("{\"name\":null,\"days\":[{\"exercises\":[{\"name\":\"Row\",\"sets\":1,\"repetitions\":1}]}]}")]
    public async Task InvalidCreation_ReturnsValidationErrorAndDoesNotCreateRoutine(string json)
    {
        await using var app = await CreateAssignedAppAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var response = await SendAsync(trainer, HttpMethod.Post, TrainerPath, JsonSerializer.Deserialize<JsonElement>(json));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.Empty((await trainer.GetFromJsonAsync<JsonElement>(TrainerPath)).GetProperty("routines").EnumerateArray());
    }

    [Fact]
    public async Task OpenApi_ListsRoutineOperations()
    {
        await using var app = await CreateAssignedAppAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var paths = (await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json")).GetProperty("paths");
        var collection = paths.GetProperty("/api/students/{studentId}/routines");
        Assert.True(collection.TryGetProperty("get", out _));
        Assert.True(collection.TryGetProperty("post", out _));
        var item = paths.GetProperty("/api/students/{studentId}/routines/{routineId}");
        foreach (var verb in new[] { "get", "put", "delete" }) Assert.True(item.TryGetProperty(verb, out _));
        Assert.True(paths.GetProperty(StudentPath).TryGetProperty("get", out _));
        Assert.True(paths.GetProperty(StudentPath + "/{routineId}").TryGetProperty("get", out _));
    }

    private static async Task<PaymentHttpApp> CreateAssignedAppAsync()
    {
        var app = await PaymentHttpApp.CreateAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Add(new StudentTrainerAssignment { GymId = 1, StudentId = 1, TrainerAccountId = "Trainer" });
        await db.SaveChangesAsync();
        return app;
    }

    private static object Publication(string name, Guid? expectedRevision = null, string exercise = "Squat") =>
        new { name, expectedRevision, days = new[] { new { exercises = new[] { Exercise(exercise) } } } };

    private static object MetadataPublication(Guid? expectedRevision, string? name, string? instructions,
        string? dayName, string? dayInstructions) => new
        {
            expectedRevision, name, instructions,
            days = new[] { new { name = dayName, instructions = dayInstructions, exercises = new[] { Exercise("Squat") } } }
        };

    private static object Exercise(string name) => new { name, sets = 3, repetitions = 8, restSeconds = 60, notes = "Controlled" };

    private static void AssertDay(JsonElement day, string name, string instructions, string exercise)
    {
        Assert.Equal(name, day.GetProperty("name").GetString());
        Assert.Equal(instructions, day.GetProperty("instructions").GetString());
        Assert.Equal(exercise, Assert.Single(Names(day)));
    }

    private static IEnumerable<string?> Names(JsonElement day) => day.GetProperty("exercises").EnumerateArray()
        .Select(exercise => exercise.GetProperty("name").GetString());

    private static Task<JsonElement> ReadAsync(HttpClient client, string path) => client.GetFromJsonAsync<JsonElement>(path);

    private static async Task<int> CreateAsync(HttpClient client, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, TrainerPath, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }
}
