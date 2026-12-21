using System.Text.Json.Serialization;
using Entity;

namespace BLL.DTOs.Students;

/// <summary>Separates safe ficha information, payment coverage and account admission.</summary>
public sealed class StudentRosterRowResponse
{
    public StudentRosterRowResponse(int id, string nombre, string apellido, string email, bool activo,
        PaymentStatus paymentStatus, DateOnly? paidThrough, DateOnly? lastPaidOn, PaymentMethod? lastPaymentMethod,
        StudentRosterAppAccessState appAccessState, DateTimeOffset? accessActivatedAt = null, DateTimeOffset? lastInvitedAt = null,
        DateOnly? registeredOn = null, bool accessRestorable = false, bool registered = false, string? trainerAccountId = null,
        bool accountLinked = false, string? trainerName = null, bool hasRoutine = false, bool hasDni = false)
    {
        Id = id;
        Nombre = nombre;
        Apellido = apellido;
        Email = email;
        Activo = activo;
        PaymentStatus = paymentStatus;
        PaidThrough = paidThrough;
        LastPaidOn = lastPaidOn;
        LastPaymentMethod = lastPaymentMethod;
        AppAccessState = appAccessState;
        AccessActivatedAt = accessActivatedAt;
        LastInvitedAt = lastInvitedAt;
        RegisteredOn = registeredOn;
        AccessRestorable = accessRestorable;
        Registered = registered;
        TrainerAccountId = trainerAccountId;
        AccountLinked = accountLinked;
        TrainerName = trainerName;
        HasRoutine = hasRoutine;
        HasDni = hasDni;
    }

    public int Id { get; }
    public string Nombre { get; }
    public string Apellido { get; }
    public string Email { get; }
    public bool Activo { get; }
    [JsonConverter(typeof(SmartEnumNameJsonConverter<PaymentStatus>))]
    public PaymentStatus PaymentStatus { get; }
    public DateOnly? PaidThrough { get; }
    public DateOnly? LastPaidOn { get; }
    [JsonConverter(typeof(SmartEnumNameJsonConverter<PaymentMethod>))]
    public PaymentMethod? LastPaymentMethod { get; }
    [JsonConverter(typeof(SmartEnumNameJsonConverter<StudentRosterAppAccessState>))]
    public StudentRosterAppAccessState AppAccessState { get; }
    public DateTimeOffset? AccessActivatedAt { get; }
    public DateTimeOffset? LastInvitedAt { get; }
    public DateOnly? RegisteredOn { get; }
    public bool AccessRestorable { get; }
    /// <summary>Whether the ficha belongs to a student who registered at least once (accepted membership or consumed invitation).</summary>
    public bool Registered { get; }
    /// <summary>The assigned trainer account identifier, if any.</summary>
    public string? TrainerAccountId { get; }
    /// <summary>Whether an account is linked to the ficha; only account-free fichas can be deleted.</summary>
    public bool AccountLinked { get; }
    /// <summary>The assigned trainer's display name (first and last name, falling back to email), if any.</summary>
    public string? TrainerName { get; }
    /// <summary>Whether the ficha has at least one routine.</summary>
    public bool HasRoutine { get; }
    /// <summary>Whether the ficha has a DNI for reception check-in; the DNI itself is never returned.</summary>
    public bool HasDni { get; }
}
