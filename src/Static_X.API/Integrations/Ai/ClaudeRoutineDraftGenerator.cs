using System.Text.Json;
using Anthropic;
using Anthropic.Core;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using BLL.DTOs.Students;
using BLL.Exceptions;
using BLL.Services.Interfaces;

namespace Static_X.API.Integrations.Ai;

/// <summary>Adapts the official Anthropic client to a non-identifying routine draft contract.</summary>
public sealed class ClaudeRoutineDraftGenerator : IRoutineDraftGenerator
{
    private const string Schema = """
        {"type":"object","additionalProperties":false,"required":["expectedRevision","title","instructions","reviewOn","days"],"properties":{"expectedRevision":{"type":"null"},"title":{"type":["string","null"],"maxLength":200},"instructions":{"type":["string","null"],"maxLength":2000},"reviewOn":{"type":"null"},"days":{"type":"array","minItems":1,"maxItems":31,"items":{"type":"object","additionalProperties":false,"required":["name","instructions","exercises"],"properties":{"name":{"type":["string","null"],"maxLength":200},"instructions":{"type":["string","null"],"maxLength":2000},"exercises":{"type":"array","minItems":1,"maxItems":50,"items":{"type":"object","additionalProperties":false,"required":["name","sets","repetitions","durationSeconds","restSeconds","notes"],"properties":{"name":{"type":"string","minLength":1,"maxLength":200},"sets":{"type":"integer","minimum":1},"repetitions":{"type":["integer","null"],"minimum":1},"durationSeconds":{"type":["integer","null"],"minimum":1},"restSeconds":{"type":["integer","null"],"minimum":0},"notes":{"type":["string","null"],"maxLength":2000}}}}}}}}}
        """;
    private readonly AnthropicClient client;
    private readonly RoutineAiOptions options;
    private readonly ILogger<ClaudeRoutineDraftGenerator> logger;

    /// <summary>Configures the official client with a bounded call timeout and externally supplied credential.</summary>
    public ClaudeRoutineDraftGenerator(RoutineAiOptions options, ILogger<ClaudeRoutineDraftGenerator> logger)
        : this(options, logger, new AnthropicClient(new ClientOptions
        {
            ApiKey = options.ApiKey, Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds)
        }))
    {
    }

    /// <summary>Accepts a client with an isolated transport for adapter verification.</summary>
    public ClaudeRoutineDraftGenerator(RoutineAiOptions options, ILogger<ClaudeRoutineDraftGenerator> logger, AnthropicClient client)
    {
        this.options = options;
        this.logger = logger;
        this.client = client;
    }

    /// <summary>Requests structured Spanish training content without student identifiers or free-form text.</summary>
    public async Task<RoutineDraftGeneration> GenerateAsync(RoutineAiBriefRequest brief, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.Messages.Create(new MessageCreateParams
            {
                Model = options.Model,
                MaxTokens = 16000,
                System = "Sos asistente de un profesor de gimnasio. Proponé solo un borrador para revisión profesional. Usá nombres de ejercicios en español, respetá las restricciones funcionales, no des consejos médicos. Usá objetivos por repeticiones o duración, nunca ambos.",
                Messages = [new UserMessageParam { Content = JsonSerializer.Serialize(brief) }],
                OutputConfig = new OutputConfig
                {
                    Effort = Effort.Medium,
                    Format = new JsonOutputFormat
                    {
                        Type = JsonSerializer.SerializeToElement("json_schema"), Schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Schema)!
                    }
                }
            }, cancellationToken);
            if (response.StopReason?.Value() == StopReason.Refusal) throw new RoutineAiDeclinedException();
            if (response.StopReason?.Value() != StopReason.EndTurn) throw new RoutineAiDeclinedException();
            var text = response.Content.Select(block => block.Value).OfType<TextBlock>().SingleOrDefault()?.Text;
            if (text is null) throw new RoutineAiDeclinedException();
            var draft = JsonSerializer.Deserialize<PublishRoutineRequest>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (draft is null) throw new RoutineAiDeclinedException();
            return new RoutineDraftGeneration(draft, "claude", options.Model,
                checked((int)response.Usage.InputTokens), checked((int)response.Usage.OutputTokens));
        }
        catch (JsonException)
        {
            throw new RoutineAiDeclinedException();
        }
        catch (AnthropicRateLimitException exception)
        {
            logger.LogWarning("Routine generator rate limited: {ExceptionType}", exception.GetType().Name);
            throw new RoutineAiUnavailableException();
        }
        catch (AnthropicServiceException exception)
        {
            logger.LogWarning("Routine generator service failed: {ExceptionType}", exception.GetType().Name);
            throw new RoutineAiUnavailableException();
        }
        catch (AnthropicIOException exception)
        {
            logger.LogWarning("Routine generator transport failed: {ExceptionType}", exception.GetType().Name);
            throw new RoutineAiUnavailableException();
        }
        catch (AnthropicException exception)
        {
            logger.LogWarning("Routine generator failed: {ExceptionType}", exception.GetType().Name);
            throw new RoutineAiUnavailableException();
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Routine generator timed out.");
            throw new RoutineAiUnavailableException();
        }
    }
}
