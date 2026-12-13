namespace Entity;

public sealed class PaymentReminderCandidate
{
    public PaymentReminderCandidate(int studentId, string studentName, DateOnly dueOn, bool hasConsent, bool hasVerifiedWhatsApp)
    {
        StudentId = studentId;
        StudentName = studentName;
        DueOn = dueOn;
        HasConsent = hasConsent;
        HasVerifiedWhatsApp = hasVerifiedWhatsApp;
    }

    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly DueOn { get; }
    public bool HasConsent { get; }
    public bool HasVerifiedWhatsApp { get; }
}
