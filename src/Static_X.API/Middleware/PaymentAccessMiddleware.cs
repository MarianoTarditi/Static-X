using System.Security.Claims;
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

    private static Task Error(HttpContext context, int status, string title)
    {
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title },
            options: (System.Text.Json.JsonSerializerOptions?)null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}
