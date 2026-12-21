using BLL.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace Static_X.API.Middleware;

// Registered only on the student and reception API branches.
public sealed class StudentApiErrorsMiddleware
{
    private readonly RequestDelegate next;
    private readonly ILogger<StudentApiErrorsMiddleware> logger;

    public StudentApiErrorsMiddleware(RequestDelegate next, ILogger<StudentApiErrorsMiddleware> logger)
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
        try
        {
            await next(context);
        }
        catch (Exception exception) when (!context.Response.HasStarted &&
            !(exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested))
        {
            var (status, title) = exception switch
            {
                StudentEmailConflictException => (409, "Ya existe un alumno con este correo electrónico en el gimnasio."),
                StudentDniConflictException => (409, "Ya hay una ficha con ese DNI en el gimnasio."),
                StudentDniRejectedException { Missing: true } => (400, "Ingresá el DNI."),
                StudentDniRejectedException => (400, "Ingresá un DNI válido de 7 u 8 dígitos."),
                StudentDniUnavailableException => (503, "La carga de DNI no está disponible en este momento."),
                ArgumentException => (400, "Los datos del alumno no son válidos."),
                _ => (500, "Se produjo un error inesperado.")
            };
            if (status == 500)
            {
                // Do not log exception messages or payloads: provider errors may contain PII/secrets.
                logger.LogError("Student API request failed. Trace identifier: {TraceIdentifier}", context.TraceIdentifier);
            }
            context.Response.Clear();
            context.Response.StatusCode = status;
            // Only the DNI conflict carries a machine code, so the web app can point at the DNI field.
            var type = exception is StudentDniConflictException ? "urn:static-x:student-dni-conflict" : null;
            await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title, Type = type },
                options: null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
        }
    }
}
