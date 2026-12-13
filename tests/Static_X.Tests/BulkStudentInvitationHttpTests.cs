using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Activations;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task BulkStudentInvitations_ReportsEachFichaAndDoesNotDuplicateQueuedDelivery()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var otherGym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, "batch-admin@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        await app.CreateAccountAsync(gym, "batch-trainer@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var admin = app.Client();
        using var trainer = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(admin, gym, "batch-admin@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(trainer, gym, "batch-trainer@example.invalid", "CorrectPassword1!")).StatusCode);

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var eligible = new Student { GymId = gym, FirstName = "Eligible", LastName = "Student", Email = "ELIGIBLE@EXAMPLE.INVALID", IsActive = true };
        var invalid = new Student { GymId = gym, FirstName = "Invalid", LastName = "Student", Email = "INVALID", IsActive = true };
        var foreign = new Student { GymId = otherGym, FirstName = "Foreign", LastName = "Student", Email = "FOREIGN@EXAMPLE.INVALID", IsActive = true };
        db.AddRange(eligible, invalid, foreign);
        await db.SaveChangesAsync();

        const string route = "/api/accounts/invitations/students/bulk";
        var request = new { batchId = Guid.NewGuid(), studentIds = new[] { eligible.Id, invalid.Id, foreign.Id, eligible.Id } };
        using var forbidden = await app.PostAsync(trainer, route, request);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var missingCsrf = await admin.PostAsJsonAsync(route, request);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        using var forbiddenPreview = await app.PostAsync(trainer, route + "/preview", request);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPreview.StatusCode);
        using var previewResponse = await app.PostAsync(admin, route + "/preview", request);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        Assert.True(previewResponse.Headers.CacheControl?.NoStore);
        var preview = (await previewResponse.Content.ReadFromJsonAsync<StudentInvitationPreviewResponse>())!;
        Assert.Equal(new[] { "Ready", "InvalidEmail", "Unavailable" }, preview.Rows.Select(row => row.Status));
        Assert.Equal("Eligible Student", preview.Rows[0].Name);
        Assert.Equal(eligible.Email, preview.Rows[0].Email);
        Assert.Null(preview.Rows[2].Email);
        Assert.Equal(0, await db.ActivationOutbox.CountAsync());
        using var mismatched = await app.PostAsync(admin, route, new { request.batchId, request.studentIds, preview.PreviewToken });
        Assert.Equal(HttpStatusCode.Conflict, mismatched.StatusCode);
        eligible.Email = "CHANGED@EXAMPLE.INVALID";
        await db.SaveChangesAsync();
        var reviewedRequest = new { request.batchId, studentIds = new[] { eligible.Id }, preview.PreviewToken };
        using var changed = await app.PostAsync(admin, route, reviewedRequest);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal("Conflict", Assert.Single((await changed.Content.ReadFromJsonAsync<BulkStudentInvitationResult[]>())!).Status);
        Assert.Equal(0, await db.ActivationOutbox.CountAsync());
        eligible.Email = "ELIGIBLE@EXAMPLE.INVALID";
        await db.SaveChangesAsync();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var confirmed = await app.PostAsync(admin, route, reviewedRequest);
            Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
            Assert.Equal("Queued", Assert.Single((await confirmed.Content.ReadFromJsonAsync<BulkStudentInvitationResult[]>())!).Status);
        }
        using var afterPreviewResponse = await app.PostAsync(admin, route + "/preview", request);
        Assert.Equal(HttpStatusCode.OK, afterPreviewResponse.StatusCode);
        Assert.Equal("AlreadyInvited", (await afterPreviewResponse.Content.ReadFromJsonAsync<StudentInvitationPreviewResponse>())!.Rows[0].Status);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await app.PostAsync(admin, route, request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var rows = await response.Content.ReadFromJsonAsync<BulkStudentInvitationResult[]>();
            Assert.Equal(new[] { (eligible.Id, "Queued"), (invalid.Id, "InvalidEmail"), (foreign.Id, "Unavailable") },
                rows!.Select(row => (row.StudentId, row.Status)));
        }
        using var nextBatch = await app.PostAsync(admin, route, new { batchId = Guid.NewGuid(), studentIds = new[] { eligible.Id } });
        Assert.Equal(HttpStatusCode.OK, nextBatch.StatusCode);
        Assert.Equal("Conflict", Assert.Single((await nextBatch.Content.ReadFromJsonAsync<BulkStudentInvitationResult[]>())!).Status);
        Assert.Equal(1, await db.ActivationOutbox.CountAsync());
    }
}
