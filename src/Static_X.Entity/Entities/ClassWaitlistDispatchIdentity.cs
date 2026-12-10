namespace Entity;

/// <summary>Freezes nonpersonal provider sending identifiers before a correlated invocation.</summary>
public sealed class ClassWaitlistDispatchIdentity
{
    public string WabaId { get; }
    public string PhoneNumberId { get; }

    public ClassWaitlistDispatchIdentity(string wabaId, string phoneNumberId)
    {
        if (!Valid(wabaId) || !Valid(phoneNumberId)) throw new ArgumentException("Invalid dispatch sending identity.");
        WabaId = wabaId;
        PhoneNumberId = phoneNumberId;
    }

    private static bool Valid(string value) => value is { Length: > 0 and <= 32 } && value.All(c => c is >= '0' and <= '9');
}
