using System.Text.Json;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Stages fee collection audit records inside the same transaction as the change they describe.</summary>
public sealed partial class PaymentRepository
{
    private static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web);

    /// <summary>Builds an audit record with the frozen actor name and the client of the current request.</summary>
    private async Task<PaymentAuditEntry> NewAuditAsync(int gymId, PaymentAuditEvent auditEvent, string actorId, DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var actor = await context.Users.AsNoTracking().Where(person => person.Id == actorId)
            .Select(person => new { person.FirstName, person.LastName, person.Email }).SingleOrDefaultAsync(cancellationToken);
        var (ip, agent) = AuditClient.From(http?.HttpContext);
        return new PaymentAuditEntry
        {
            GymId = gymId,
            Event = auditEvent,
            OccurredAtUtc = occurredAt.UtcDateTime,
            ActorId = actorId,
            ActorName = AuditClient.DisplayName(actor?.FirstName, actor?.LastName, actor?.Email ?? actorId),
            IpAddress = ip,
            UserAgent = agent,
            DeviceLabel = agent is null ? null : DeviceLabelParser.Parse(agent)
        };
    }

    /// <summary>Freezes the student's full name and identifier in the audit record.</summary>
    private async Task WithStudentAsync(PaymentAuditEntry entry, int studentId, CancellationToken cancellationToken)
    {
        var student = await context.Alumnos.AsNoTracking().Where(s => s.GymId == entry.GymId && s.Id == studentId)
            .Select(s => new { s.FirstName, s.LastName }).SingleOrDefaultAsync(cancellationToken);
        entry.StudentId = studentId;
        entry.StudentName = AuditClient.DisplayName(student?.FirstName, student?.LastName, null);
    }

    /// <summary>Serializes the audited fields of a payment row.</summary>
    private static string PaymentSnapshot(Payment payment) => JsonSerializer.Serialize(new
    {
        payment.Id, payment.Sequence, payment.PaidOn, Method = payment.Method.Value, payment.AmountCents, payment.CoverageStart,
        payment.ExtensionStart, payment.CoverageEndExclusive, payment.PriceId, payment.VoidedAt, payment.VoidReason
    }, SnapshotJson);

    /// <summary>Serializes the audited fields of a general tariff row.</summary>
    private static string PriceSnapshot(GymPassPrice price) =>
        JsonSerializer.Serialize(new { price.Id, price.EffectiveFrom, price.AmountCents }, SnapshotJson);

    /// <summary>Serializes the audited fields of a cash closing.</summary>
    private static string CashSnapshot(CashClosing closing) => JsonSerializer.Serialize(new
    {
        closing.BusinessDate, closing.ExpectedCashCents, closing.CountedCashCents, closing.Explanation
    }, SnapshotJson);
}
