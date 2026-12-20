using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BLL.DTOs.Activations;
using BLL.Exceptions;
using Microsoft.AspNetCore.DataProtection;

namespace BLL;

/// <summary>Coordinates bounded initial invitations to explicitly selected students.</summary>
public sealed partial class ActivationService
{
    /// <summary>Previews recipients and protects the exact eligible selection for confirmation.</summary>
    public async Task<StudentInvitationPreviewResponse> PreviewStudentInvitationsAsync(int gymId, string actorId, Guid revision,
        BulkStudentInvitationRequest request, CancellationToken ct)
    {
        var ids = ValidateStudentInvitationBatch(gymId, actorId, revision, request);
        var targets = await repository.ReadStudentInvitationPreviewAsync(gymId, actorId, revision, ids, ct);
        var rows = ids.Select(id =>
        {
            if (!targets.TryGetValue(id, out var target)) return new StudentInvitationPreviewRow(id, null, null, "Unavailable");
            var email = target.Email.Trim();
            return new StudentInvitationPreviewRow(id, target.Name, email,
                target.AlreadyInvited ? "AlreadyInvited" : IsBulkRecipientValid(email) ? "Ready" : "InvalidEmail");
        }).ToArray();
        var recipients = rows.Where(row => row.Status == "Ready").ToDictionary(row => row.StudentId, row => FingerprintRecipient(row.Email!));
        var token = StudentInvitationPreviewProtector(gymId, actorId, revision, request.BatchId).Protect(JsonSerializer.Serialize(recipients));
        return new StudentInvitationPreviewResponse(rows, token);
    }

    /// <summary>Validates the batch and returns a separate result for each selected ficha.</summary>
    public async Task<IReadOnlyList<BulkStudentInvitationResult>> InviteStudentsAsync(int gymId, string actorId, Guid revision,
        BulkStudentInvitationRequest request, CancellationToken ct)
    {
        var distinct = ValidateStudentInvitationBatch(gymId, actorId, revision, request);
        var reviewed = ReadReviewedRecipients(gymId, actorId, revision, request, distinct);
        RequireKeyRing();
        var targets = await repository.ReadBulkInvitationTargetsAsync(gymId, actorId, revision, distinct, ct);
        var actorHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(actorId)));
        var results = new List<BulkStudentInvitationResult>(distinct.Length);
        foreach (var studentId in distinct)
        {
            ct.ThrowIfCancellationRequested();
            if (!targets.TryGetValue(studentId, out var email))
            {
                results.Add(new BulkStudentInvitationResult(studentId, "Unavailable"));
                continue;
            }
            var recipient = email.Trim();
            if (reviewed is not null && reviewed[studentId] != FingerprintRecipient(recipient))
            {
                results.Add(new BulkStudentInvitationResult(studentId, "Conflict"));
                continue;
            }
            if (!IsBulkRecipientValid(recipient))
            {
                results.Add(new BulkStudentInvitationResult(studentId, "InvalidEmail"));
                continue;
            }
            var id = Guid.NewGuid();
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var payload = protection.CreateProtector("Static-X.ActivationDelivery.v1", id.ToString("N")).Protect(token);
            var key = FormattableString.Invariant($"bulk:{actorHash}:{request.BatchId:N}:{studentId}");
            var now = clock.GetUtcNow();
            try
            {
                var account = await repository.InviteBulkStudentAsync(gymId, actorId, revision, key, recipient, studentId,
                    Hash(token), id, payload, now, now.AddHours(24), ct);
                results.Add(new BulkStudentInvitationResult(studentId, account is null ? "Unavailable" : "Queued"));
            }
            catch (Exception exception) when (exception is DAL.Repositories.Exceptions.ProvisioningConflictException
                or DAL.Repositories.Exceptions.PlatformAccountMembershipException)
            {
                results.Add(new BulkStudentInvitationResult(studentId, "Conflict"));
            }
        }
        return results;
    }

    /// <summary>Validates selected authority and bounds and normalizes the batch IDs.</summary>
    private static int[] ValidateStudentInvitationBatch(int gymId, string actorId, Guid revision, BulkStudentInvitationRequest request)
    {
        if (gymId <= 0 || revision == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450)
            throw new UnauthorizedAccessException();
        if (request is null || request.BatchId == Guid.Empty || request.StudentIds is not { Length: >= 1 and <= 200 } ids || ids.Any(id => id <= 0))
            throw new ArgumentException("Invalid bulk student invitation request.", nameof(request));
        return ids.Distinct().ToArray();
    }

    /// <summary>Checks the exact set of eligible rows when a preview token was supplied.</summary>
    private Dictionary<int, string>? ReadReviewedRecipients(int gymId, string actorId, Guid revision, BulkStudentInvitationRequest request, int[] ids)
    {
        if (request.PreviewToken is null) return null;
        try
        {
            var recipients = JsonSerializer.Deserialize<Dictionary<int, string>>(
                StudentInvitationPreviewProtector(gymId, actorId, revision, request.BatchId).Unprotect(request.PreviewToken));
            if (recipients is null || recipients.Count != ids.Length || !ids.All(recipients.ContainsKey)) throw new ProvisioningConflictException();
            return recipients;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            throw new ProvisioningConflictException();
        }
    }

    /// <summary>Scopes a preview token to the selected workspace, administrator and batch.</summary>
    private IDataProtector StudentInvitationPreviewProtector(int gymId, string actorId, Guid revision, Guid batchId) =>
        protection.CreateProtector("Static-X.StudentInvitationPreview.v1", FormattableString.Invariant($"{gymId}:{revision:N}:{batchId:N}"), actorId);

    /// <summary>Applies the existing invitation recipient rules to ficha contact email.</summary>
    private static bool IsBulkRecipientValid(string email) => email.Length <= 256 &&
        System.Net.Mail.MailAddress.TryCreate(email, out var address) && address.Address == email;

    /// <summary>Fingerprints the exact displayed contact address for confirmation.</summary>
    private static string FingerprintRecipient(string email) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email)));
}
