using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task AttendanceReport_CountsOnlyPresentMarksOnLocalClassDatesForSelectedAdmin()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using (var scope = Scope(app, out var db))
        {
            var boundary = new DateTimeOffset(2026, 12, 5, 3, 0, 0, TimeSpan.Zero);
            void Seed(string name, DateTimeOffset startsAt, bool? present, bool cancelled = false)
            {
                var id = Guid.NewGuid();
                db.GymClassSessions.Add(new GymClassSession { Id = id, GymId = 1, TrainerAccountId = "Trainer",
                    Name = name, StartsAt = startsAt, EndsAt = startsAt.AddHours(1), Capacity = 2,
                    Revision = Guid.NewGuid(), IsCancelled = cancelled });
                if (present.HasValue)
                    db.ClassAttendances.Add(new ClassAttendance { GymId = 1, ClassId = id, StudentId = 1,
                        Present = present.Value, MarkedAt = boundary.AddDays(2), MarkedBy = "Trainer" });
            }
            Seed("Fuerza", boundary.AddDays(-1), true);
            Seed("Fuerza", boundary.AddTicks(-1), true);
            Seed("Yoga", boundary.AddHours(-3), true);
            Seed("Fuerza", boundary, true);
            Seed("Fuerza", boundary.AddHours(-4), false);
            Seed("Yoga", boundary.AddHours(-5), true, cancelled: true);
            Seed("Pilates", boundary.AddHours(-6), null);
            await db.SaveChangesAsync();
        }

        const string path = "/api/classes/attendance/report?from=2026-12-04&to=2026-12-04";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var response = await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, report.GetProperty("totalPresent").GetInt64());
        Assert.Equal(new[] { ("Fuerza", 2L), ("Yoga", 1L) }, report.GetProperty("activities").EnumerateArray()
            .Select(item => (item.GetProperty("activity").GetString()!, item.GetProperty("presentCount").GetInt64())).ToArray());

        const string exportPath = "/api/classes/attendance/report/export";
        var period = new { from = "2026-12-04", to = "2026-12-04" };
        using var exportDenied = await app.PostAsync(trainer, exportPath, period);
        Assert.Equal(HttpStatusCode.Forbidden, exportDenied.StatusCode);
        using var export = await app.PostAsync(admin, exportPath, period);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.True(export.Headers.CacheControl?.NoStore);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", export.Content.Headers.ContentType?.MediaType);
        using var stream = await export.Content.ReadAsStreamAsync();
        using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
        var sheet = workbook.Worksheet("Asistencias");
        Assert.Equal(new DateTime(2026, 12, 4), sheet.Cell(1, 2).GetDateTime());
        Assert.Equal(new DateTime(2026, 12, 4), sheet.Cell(1, 4).GetDateTime());
        Assert.Equal(new[] { ("Fuerza", 2d), ("Yoga", 1d), ("Total", 3d) }, Enumerable.Range(4, 3)
            .Select(row => (sheet.Cell(row, 1).GetString(), sheet.Cell(row, 2).GetDouble())).ToArray());
        Assert.Equal(6, sheet.LastRowUsed()!.RowNumber());

        using var empty = await admin.GetAsync("/api/classes/attendance/report?from=2026-12-06&to=2026-12-06");
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty((await empty.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("activities").EnumerateArray());
        using var invalid = await admin.GetAsync("/api/classes/attendance/report?from=2026-12-05&to=2026-12-04");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Attendance_AssignedTrainerCanCorrectMarksWithoutChangingTheBooking()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        var session = await ScheduleAsync(app, admin);
        await ExpectAsync(SendAsync(student, HttpMethod.Post, Booking(session)), HttpStatusCode.NoContent);
        var roster = $"/api/classes/{session.Id}/attendance";
        var mark = roster + "/1";


        using var before = await trainer.GetAsync(roster);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await before.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("present").ValueKind);
        await ExpectAsync(SendAsync(trainer, HttpMethod.Put, mark, new { present = true }), HttpStatusCode.Conflict, "La clase todavía no comenzó.");

        app.Clock.Now = StartInstant;
        using var noCsrf = await SendAsync(trainer, HttpMethod.Put, mark, new { present = true }, csrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        await ExpectAsync(SendAsync(trainer, HttpMethod.Put, mark, new { present = true }), HttpStatusCode.NoContent);
        await ExpectAsync(SendAsync(trainer, HttpMethod.Put, mark, new { present = false }), HttpStatusCode.NoContent);
        using var after = await trainer.GetAsync(roster);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.False((await after.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("present").GetBoolean());
        using var scope = Scope(app, out var db);
        Assert.Single(await db.ClassAttendances.ToArrayAsync());
        Assert.Null((await db.ClassBookings.SingleAsync()).ReleasedAt);
    }
}
