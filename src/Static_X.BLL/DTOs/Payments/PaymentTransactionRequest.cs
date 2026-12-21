using System.ComponentModel.DataAnnotations;
using Entity;

namespace BLL.DTOs.Payments;

/// <summary>Defines inclusive paid-on bounds and optional filters for gym transactions.</summary>
public sealed class PaymentTransactionRequest
{
    public PaymentTransactionRequest() { }

    [Required]
    public DateOnly? From { get; set; }

    [Required]
    public DateOnly? To { get; set; }

    public PaymentMethod? Method { get; set; }
    public string? VoidState { get; set; } = "all";
    public string? StudentName { get; set; }
    public long? PaymentId { get; set; }
    /// <summary>Whitelisted sort key: registered (default), receipt, student, method or amount.</summary>
    public string? Sort { get; set; }
    /// <summary>Sort direction: desc (default) or asc.</summary>
    public string? Direction { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
