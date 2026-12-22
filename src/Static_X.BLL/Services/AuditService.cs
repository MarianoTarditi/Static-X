using System.Globalization;
using System.Text.Json;
using BLL.DTOs.Audit;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates audit report filters, applies the Argentine calendar period and rebuilds traceability and sessions from the audit records.</summary>
public sealed class AuditService : IAuditService
{
    private static readonly TimeZoneInfo BusinessZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
    private const int DefaultDays = 30;
    private const int MaximumDays = 366;

    private readonly IAuditRepository repository;
    private readonly TimeProvider clock;

    /// <summary>Receives the audit repository and the clock that defines today.</summary>
    public AuditService(IAuditRepository repository, TimeProvider clock)
    {
        this.repository = repository;
        this.clock = clock;
    }

    /// <summary>Lists fee collection records of the period with their field changes, newest first.</summary>
    public async Task<PaymentAuditPageResponse> PaymentEntriesAsync(int gymId, PaymentAuditRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireGym(gymId);
        var (from, to) = Period(request.From, request.To);
        var offset = Offset(request.Page, request.PageSize);
        PaymentAuditEvent? auditEvent = null;
        if (request.Event is int value && !PaymentAuditEvent.TryFromValue(value, out auditEvent)) throw Invalid();
        var page = await repository.PaymentEntriesAsync(gymId, StartUtc(from).UtcDateTime, StartUtc(to.AddDays(1)).UtcDateTime, Text(request.Student), Text(request.User),
            auditEvent, offset, request.PageSize, ct);
        return new PaymentAuditPageResponse(page.Items.Select(MapPayment).ToArray(), from, to, request.Page, request.PageSize,
            page.TotalCount);
    }

    /// <summary>Rebuilds how a student's fee reached its current state: original state, ordered transformations and current state.</summary>
    public async Task<StudentPaymentTraceResponse?> StudentTraceAsync(int gymId, int studentId, CancellationToken ct = default)
    {
        RequireGym(gymId);
        if (studentId <= 0) throw Invalid();
        var trail = await repository.StudentTrailAsync(gymId, studentId, ct);
        if (trail is null) return null;
        var entries = trail.Entries.Where(e => e.Event == PaymentAuditEvent.PaymentRegistered || e.Event == PaymentAuditEvent.PaymentVoided).ToArray();
        // Without records the current state is also the original one; it predates the audit when the student already had payments.
        if (entries.Length == 0)
            return new StudentPaymentTraceResponse(trail.StudentId, trail.StudentName, trail.IsDeleted, trail.CurrentPaidUntil, trail.ValidPayments > 0,
                Array.Empty<PaymentAuditItemResponse>(), trail.CurrentPaidUntil, trail.ValidPayments);
        var first = entries[0];
        var beforeAudit = first.PaidUntilBefore is not null || first.Before is not null;
        return new StudentPaymentTraceResponse(trail.StudentId, trail.StudentName, trail.IsDeleted, first.PaidUntilBefore, beforeAudit,
            entries.Select(MapPayment).ToArray(), trail.CurrentPaidUntil, trail.ValidPayments);
    }

    /// <summary>Lists one row per session started in the period with its state, duration and origin, newest first.</summary>
    public async Task<SessionReportPageResponse> SessionsAsync(int? gymId, SessionAuditRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (gymId is not null) RequireGym(gymId.Value);
        var (from, to) = Period(request.From, request.To);
        var offset = Offset(request.Page, request.PageSize);
        var slice = await repository.SessionsAsync(gymId, StartUtc(from).UtcDateTime, StartUtc(to.AddDays(1)).UtcDateTime, Text(request.User), ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var sessions = slice.Logins.Where(login => login.SessionId is not null)
            .Select(login => BuildSession(login, slice.LaterEvents, now))
            .OrderByDescending(row => row.StartedAt).ThenBy(row => row.SessionId).ToArray();
        return new SessionReportPageResponse(sessions.Skip(offset).Take(request.PageSize).ToArray(), from, to, request.Page,
            request.PageSize, sessions.Length);
    }

    /// <summary>Lists the session event log of the period, newest first, including failed sign-ins with their stored reason.</summary>
    public async Task<SessionEventPageResponse> SessionEventsAsync(int? gymId, SessionEventAuditRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (gymId is not null) RequireGym(gymId.Value);
        var (from, to) = Period(request.From, request.To);
        var offset = Offset(request.Page, request.PageSize);
        SessionAuditEvent? auditEvent = null;
        if (request.Event is int value && !SessionAuditEvent.TryFromValue(value, out auditEvent)) throw Invalid();
        var page = await repository.SessionEventsAsync(gymId, StartUtc(from).UtcDateTime, StartUtc(to.AddDays(1)).UtcDateTime, Text(request.User),
            auditEvent, offset, request.PageSize, ct);
        var items = page.Items.Select(row => new SessionEventItemResponse(row.Id, row.Event, Utc(row.OccurredAtUtc), row.AccountId, row.Email,
            row.SessionId, row.FailureReason, row.AdministratorEmail, row.IpAddress, row.DeviceLabel, row.UserAgent)).ToArray();
        return new SessionEventPageResponse(items, from, to, request.Page, request.PageSize, page.TotalCount);
    }

    /// <summary>Determines how a session ended: the first closing event of that session or of the whole person, or its expiration.</summary>
    private static SessionReportItemResponse BuildSession(SessionAuditEntry login, IReadOnlyList<SessionAuditEntry> later, DateTime now)
    {
        var start = login.OccurredAtUtc;
        var ending = later.Where(row => row.AccountId == login.AccountId && row.OccurredAtUtc >= start &&
                (row.SessionId == login.SessionId || row.SessionId is null && EndsEverySession(row.Event)))
            .OrderBy(row => row.OccurredAtUtc).ThenBy(row => row.Id).FirstOrDefault();
        var expires = login.SessionExpiresAtUtc;
        DateTime? end;
        string status;
        if (ending is not null && (expires is null || ending.OccurredAtUtc < expires))
        {
            end = ending.OccurredAtUtc;
            status = StatusOf(ending.Event);
        }
        else if (expires is not null && expires <= now)
        {
            // Natural expiration is never written: it is deduced from the session's own deadline.
            end = expires;
            status = "Expired";
        }
        else
        {
            end = null;
            status = "Active";
        }
        var minutes = (int)Math.Max(0, Math.Floor(((end ?? now) - start).TotalMinutes));
        return new SessionReportItemResponse(login.SessionId!.Value, login.AccountId, login.Email, Utc(start), end is null ? null : Utc(end.Value),
            status, minutes, login.IpAddress, login.DeviceLabel);
    }

    /// <summary>Returns whether a person-wide event invalidates every open session of that person.</summary>
    private static bool EndsEverySession(SessionAuditEvent auditEvent) => auditEvent == SessionAuditEvent.PasswordChanged ||
        auditEvent == SessionAuditEvent.PasswordReset || auditEvent == SessionAuditEvent.BlockedByAdministrator;

    /// <summary>Maps the closing event of a session to its machine-readable status.</summary>
    private static string StatusOf(SessionAuditEvent auditEvent) =>
        auditEvent == SessionAuditEvent.Logout ? "Logout"
        : auditEvent == SessionAuditEvent.SessionRevoked ? "Revoked"
        : auditEvent == SessionAuditEvent.OtherSessionsRevoked ? "OtherSessionsRevoked"
        : auditEvent == SessionAuditEvent.SessionReplaced ? "Replaced"
        : auditEvent == SessionAuditEvent.PasswordChanged ? "PasswordChanged"
        : auditEvent == SessionAuditEvent.PasswordReset ? "PasswordReset"
        : "Blocked";

    /// <summary>Maps a fee collection record, turning its row snapshots into the list of fields that changed.</summary>
    private static PaymentAuditItemResponse MapPayment(PaymentAuditEntry row) => new(row.Id, row.Event, Utc(row.OccurredAtUtc), row.ActorName,
        row.StudentId, row.StudentName, row.PaymentId, row.AmountCents, row.Method, row.PaidUntilBefore, row.PaidUntilAfter, row.Detail,
        Changes(row.Before, row.After), row.IpAddress, row.DeviceLabel);

    /// <summary>Compares two JSON row snapshots field by field and keeps only the fields whose value differs.</summary>
    internal static IReadOnlyList<AuditFieldChangeResponse> Changes(string? before, string? after)
    {
        var old = Fields(before);
        var current = Fields(after);
        // The row identifier is kept in the snapshot but never reported as a change.
        return old.Keys.Concat(current.Keys).Distinct(StringComparer.Ordinal).Where(field => field != "id")
            .Select(field => new AuditFieldChangeResponse(field, old.GetValueOrDefault(field), current.GetValueOrDefault(field)))
            .Where(change => change.Before != change.After).ToArray();
    }

    /// <summary>Reads a flat JSON object into field names and their textual values; null values are dropped.</summary>
    private static Dictionary<string, string> Fields(string? json)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(json)) return result;
        using var document = JsonDocument.Parse(json);
        foreach (var property in document.RootElement.EnumerateObject())
            if (property.Value.ValueKind != JsonValueKind.Null)
                result[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : property.Value.GetRawText();
        return result;
    }

    /// <summary>Resolves the inclusive period: by default the last thirty days up to today in Argentina.</summary>
    private (DateOnly From, DateOnly To) Period(DateOnly? from, DateOnly? to)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), BusinessZone).DateTime);
        var end = to ?? (from is null ? today : from.Value.AddDays(DefaultDays - 1) > today ? today : from.Value.AddDays(DefaultDays - 1));
        var start = from ?? end.AddDays(-(DefaultDays - 1));
        if (start > end || end.DayNumber - start.DayNumber >= MaximumDays) throw Invalid();
        return (start, end);
    }

    /// <summary>Converts the start of an Argentine calendar day to UTC.</summary>
    private static DateTimeOffset StartUtc(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, BusinessZone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Marks a stored UTC time as UTC for the API.</summary>
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>Validates the page and returns its offset.</summary>
    private static int Offset(int page, int pageSize)
    {
        var offset = ((long)page - 1) * pageSize;
        if (page < 1 || pageSize is < 1 or > 100 || offset > int.MaxValue) throw Invalid();
        return (int)offset;
    }

    /// <summary>Normalizes an optional search text, refusing overly long values.</summary>
    private static string? Text(string? value)
    {
        if (value?.Length > 100) throw Invalid();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Refuses a missing gym.</summary>
    private static void RequireGym(int gymId)
    {
        if (gymId <= 0) throw new UnauthorizedAccessException();
    }

    /// <summary>Builds the validation error the API turns into a 400 response.</summary>
    private static ArgumentException Invalid() => new("Invalid audit query.", "request");
}
