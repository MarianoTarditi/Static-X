using System.Security.Claims;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;

namespace Static_X.API.Middleware;

public sealed class PaymentAccessMiddleware
{
    private readonly RequestDelegate next;
    private readonly ILogger<PaymentAccessMiddleware> logger;

    public PaymentAccessMiddleware(RequestDelegate next, ILogger<PaymentAccessMiddleware> logger)
    { this.next = next; this.logger = logger; }

    public async Task InvokeAsync(HttpContext context, IPaymentService payments)
    {
        var endpoint = context.GetEndpoint();
        var paymentApi = endpoint?.Metadata.GetMetadata<PaymentApiAttribute>() is not null;
        if (paymentApi) context.Response.Headers.CacheControl = "no-store";
        if (context.User.Identity?.IsAuthenticated == true && context.User.IsInRole("Student") &&
            endpoint?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() is not null &&
            endpoint.Metadata.GetMetadata<AllowWithoutPaymentAttribute>() is null)
        {
            try
            {
                if (!AccountScope.TryGetGymId(context.User, out var gym) || gym is null ||
                    context.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } account ||
                    !await payments.HasCoverageAsync(gym.Value, account, context.RequestAborted))
                { await Error(context, 403, "Se requiere cobertura de pagos vigente."); return; }
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Live payment coverage lookup failed.");
                await Error(context, 503, "La consulta de cobertura de pagos no está disponible temporalmente."); return;
            }
        }
        if (!paymentApi) { await next(context); return; }
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { throw; }
        catch (PaymentRejectedException rejection)
        {
            logger.LogWarning(rejection, "Payment rejected: {Reason}", rejection.Reason);
            await Rejection(context, rejection.Reason);
        }
        catch (UnauthorizedAccessException) { await Error(context, 403, "No tiene permiso para realizar esta operación de pagos."); }
        catch (KeyNotFoundException) { await Error(context, 404, "No se encontró el destino del pago."); }
        catch (ArgumentException) { await Error(context, 400, "La solicitud de pago no es válida."); }
        catch (InvalidOperationException) { await Error(context, 409, "El estado de pagos entra en conflicto con esta solicitud. Solicite una nueva vista previa; no se pueden reemplazar las fechas de las tarifas."); }
        catch (Exception exception)
        {
            logger.LogError(exception, "Payment operation failed.");
            await Error(context, 503, "El servicio de pagos no está disponible temporalmente.");
        }
    }

    /// <summary>Maps a payment rejection reason to its HTTP status, machine-readable problem type and safe Spanish title.</summary>
    private static Task Rejection(HttpContext context, PaymentRejectionReason reason) => reason switch
    {
        var item when item == PaymentRejectionReason.TariffMissing => Error(context, 409,
            "No hay un precio vigente para ese período. Configurá la tarifa general o, si el alumno tiene un plan, el precio del plan.", "urn:static-x:payment-tariff-missing"),
        var item when item == PaymentRejectionReason.StudentInactive => Error(context, 409,
            "La ficha del alumno está inactiva. Reactivala para poder registrar el pago.", "urn:static-x:payment-student-inactive"),
        var item when item == PaymentRejectionReason.PaidOnOutOfRange => Error(context, 400,
            "La fecha de pago no puede ser futura ni anterior al último pago válido del alumno.", "urn:static-x:payment-date-out-of-range"),
        var item when item == PaymentRejectionReason.StalePreview => Error(context, 409,
            "El cálculo cambió mientras lo revisabas. Pedí una nueva vista previa.", "urn:static-x:payment-preview-stale"),
        var item when item == PaymentRejectionReason.IdempotencyConflict => Error(context, 409,
            "Esta confirmación ya se había usado con otros datos. Pedí una nueva vista previa.", "urn:static-x:payment-idempotency-conflict"),
        var item when item == PaymentRejectionReason.MethodNotAccepted => Error(context, 400,
            "Ese medio de pago ya no se acepta. Elegí efectivo o transferencia.", "urn:static-x:payment-method-not-accepted"),
        _ => Error(context, 409, "El estado de pagos cambió. Pedí una nueva vista previa.")
    };

    private static Task Error(HttpContext context, int status, string title, string? type = null)
    {
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title, Type = type },
            options: (System.Text.Json.JsonSerializerOptions?)null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}
