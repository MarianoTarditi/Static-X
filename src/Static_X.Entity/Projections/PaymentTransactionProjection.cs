namespace Entity;

/// <summary>Represents a ledger row joined to the student's current name, without audit details.</summary>
public sealed class PaymentTransactionProjection
{
    public long Id { get; }
    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly PaidOn { get; }
    public DateTimeOffset RegisteredAt { get; }
    public PaymentMethod Method { get; }
    public long AmountCents { get; }
    public bool IsVoid { get; }

    public PaymentTransactionProjection(long id, int studentId, string studentName, DateOnly paidOn,
        DateTimeOffset registeredAt, PaymentMethod method, long amountCents, bool isVoid)
    {
        Id = id;
        StudentId = studentId;
        StudentName = studentName;
        PaidOn = paidOn;
        RegisteredAt = registeredAt;
        Method = method;
        AmountCents = amountCents;
        IsVoid = isVoid;
    }
}
