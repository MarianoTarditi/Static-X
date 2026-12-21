namespace Entity;

/// <summary>A read-only ficha projection without account, invitation or ledger identifiers.</summary>
public sealed class StudentRosterRow
{
    public StudentRosterRow() { }

    public int Id { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public PaymentStatus PaymentStatus { get; init; } = null!;
    public DateOnly? CoverageEndExclusive { get; init; }
    public DateOnly? LastPaidOn { get; init; }
    public PaymentMethod? LastPaymentMethod { get; init; }
    public StudentRosterAppAccessState AppAccessState { get; init; } = null!;
    /// <summary>True when the only access cause is the gym-owned Student membership suspension, restorable by ficha reactivation.</summary>
    public bool AccessRestorable { get; init; }
    public bool Registered { get; init; }
    /// <summary>True when an account is linked to the ficha; such a ficha can never be deleted.</summary>
    public bool AccountLinked { get; init; }
    public DateTime? AccessActivatedAt { get; init; }
    public DateTime? LastInvitedAt { get; init; }
    public DateOnly? RegisteredOn { get; init; }
    /// <summary>The assigned trainer account, if any; trainer assignment never limits staff visibility.</summary>
    public string? TrainerAccountId { get; init; }
    /// <summary>The assigned trainer's person first name, if any.</summary>
    public string? TrainerFirstName { get; init; }
    /// <summary>The assigned trainer's person last name, if any.</summary>
    public string? TrainerLastName { get; init; }
    /// <summary>The assigned trainer's person email, used as display fallback.</summary>
    public string? TrainerEmail { get; init; }
    /// <summary>True when the ficha has at least one routine.</summary>
    public bool HasRoutine { get; init; }
    /// <summary>True when the ficha has a DNI lookup; the lookup itself is never projected.</summary>
    public bool HasDni { get; init; }
}
