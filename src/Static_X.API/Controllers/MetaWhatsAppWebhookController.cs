using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;
using Static_X.API.Integrations;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/webhooks/meta/whatsapp")]
[AllowAnonymous]
public sealed class MetaWhatsAppWebhookController : ControllerBase
{
    private readonly MetaWhatsAppWebhook webhook;
    private readonly ILogger<MetaWhatsAppWebhookController> logger;

    public MetaWhatsAppWebhookController(MetaWhatsAppWebhook webhook, ILogger<MetaWhatsAppWebhookController> logger)
    {
        this.webhook = webhook;
        this.logger = logger;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Validar la suscripción de recepción de WhatsApp")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public IActionResult Get()
    {
        if (!webhook.Enabled) return Unavailable();
        string? Single(string key) => Request.Query.TryGetValue(key, out var values) && values.Count == 1 ? values[0] : null;
        var challenge = Single("hub.challenge");
        return webhook.VerifySubscription(Single("hub.mode"), Single("hub.verify_token"), challenge)
            ? Content(challenge!, "text/plain") : StatusCode(403);
    }

    [HttpPost]
    [AdministrativeQueryResponse]
    [IgnoreAntiforgeryToken] // Only this signed provider action is exempt; sibling cookie-authenticated writes are unchanged.
    [RequestSizeLimit(MetaWhatsAppWebhook.MaximumBodyBytes)]
    [EndpointSummary("Recibir eventos autenticados de WhatsApp")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Post(CancellationToken cancellationToken)
    {
        if (!webhook.Enabled) return Unavailable();
        if (Request.ContentLength > MetaWhatsAppWebhook.MaximumBodyBytes) return StatusCode(413);
        if (!Request.Headers.TryGetValue("X-Hub-Signature-256", out var signatures) || signatures.Count != 1) return Unauthorized();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            // Never decode, normalize or model-bind before checking the exact signed bytes.
            var buffer = new byte[MetaWhatsAppWebhook.MaximumBodyBytes + 1];
            var length = 0;
            while (length < buffer.Length)
            {
                var read = await Request.Body.ReadAsync(buffer.AsMemory(length), timeout.Token);
                if (read == 0) break;
                length += read;
            }
            if (length > MetaWhatsAppWebhook.MaximumBodyBytes) return StatusCode(413);
            var body = buffer[..length];
            if (!webhook.Authenticate(body, signatures[0])) return Unauthorized();
            // Parsing/shape failures are isolated from verifier failures: persistence must remain retryable.
            if (!await webhook.ProcessAsync(body, timeout.Token))
                return Problem(statusCode: 400, title: "El evento recibido no es válido.");
            return Ok();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return StatusCode(413);
        }
        catch (Exception)
        {
            // Do not record provider payloads, sender IDs, query strings, signatures or exception details.
            logger.LogWarning("Inbound WhatsApp processing is temporarily unavailable.");
            return Unavailable();
        }
    }

    private ObjectResult Unavailable() => Problem(statusCode: 503, title: "La recepción de eventos no está disponible temporalmente.");
}
