using Microsoft.AspNetCore.Mvc;

namespace Static_X.API.Middleware;

public sealed class InvitationApiErrorsMiddleware
{
    private readonly RequestDelegate next;
    private readonly ILogger<InvitationApiErrorsMiddleware> logger;

    public InvitationApiErrorsMiddleware(RequestDelegate next, ILogger<InvitationApiErrorsMiddleware> logger)
    {
        this.next = next;
        this.logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        try { await next(context); }
        catch (Exception exception) when (!context.Response.HasStarted &&
            !(exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested))
        {
            var (status, title) = exception switch
            {
                UnauthorizedAccessException => (403, "No tiene permiso para acceder a las invitaciones."),
                ArgumentException => (400, "La solicitud de invitación no es válida."),
                BLL.Exceptions.InvitationCooldownException => (409, "Puede reenviar la invitación una hora después de la última solicitud de envío."),
                BLL.Exceptions.ProvisioningConflictException => (409, "La invitación entra en conflicto con el estado actual."),
                InvalidOperationException => (503, "El servicio de invitaciones no está disponible."),
                _ => (500, "Se produjo un error inesperado.")
            };
            if (status >= 500) logger.LogError("Invitation request failed. Trace identifier: {TraceIdentifier}", context.TraceIdentifier);
            context.Response.Clear();
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title },
                options: null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
        }
    }
}
