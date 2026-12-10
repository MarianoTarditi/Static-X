using System.Text.Json.Serialization;
using Entity;

namespace BLL.DTOs.Students;

/// <summary>Separates safe ficha information, payment coverage and account admission.</summary>
public sealed class StudentRosterRowResponse
{
    public StudentRosterRowResponse(int id, string nombre, string apellido, string email, bool activo,
        PaymentStatus paymentStatus, DateOnly? paidThrough, DateOnly? lastPaidOn, PaymentMethod? lastPaymentMethod,
        StudentRosterAppAccessState appAccessState)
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
    }

    public int Id { get; }
    public string Nombre { get; }
    public string Apellido { get; }
    public string Email { get; }
    public bool Activo { get; }
    [JsonConverter(typeof(JsonStringEnumConverter<PaymentStatus>))]
    public PaymentStatus PaymentStatus { get; }
    public DateOnly? PaidThrough { get; }
    public DateOnly? LastPaidOn { get; }
    [JsonConverter(typeof(JsonStringEnumConverter<PaymentMethod>))]
    public PaymentMethod? LastPaymentMethod { get; }
    [JsonConverter(typeof(JsonStringEnumConverter<StudentRosterAppAccessState>))]
    public StudentRosterAppAccessState AppAccessState { get; }
}
