using System.Text.Json;
using System.Text.Json.Nodes;
using BLL.DTOs.Students;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using Google.GenAI;
using Google.GenAI.Types;

namespace Static_X.API.Integrations.Ai;

/// <summary>Adapts the official Google Gen AI client to a minimized routine draft contract.</summary>
public sealed class GeminiRoutineAiProvider : IRoutineAiProvider, IDisposable
{
    private const string Schema = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["expectedRevision", "title", "instructions", "reviewOn", "days"],
          "properties": {
            "expectedRevision": { "type": "null" },
            "title": { "type": ["string", "null"] },
            "instructions": { "type": ["string", "null"] },
            "reviewOn": { "type": "null" },
            "days": {
              "type": "array", "minItems": 1, "maxItems": 31,
              "items": {
                "type": "object", "additionalProperties": false,
                "required": ["name", "instructions", "exercises"],
                "properties": {
                  "name": { "type": ["string", "null"] },
                  "instructions": { "type": ["string", "null"] },
                  "exercises": {
                    "type": "array", "minItems": 1, "maxItems": 50,
                    "items": {
                      "type": "object", "additionalProperties": false,
                      "required": ["name", "sets", "repetitions", "durationSeconds", "restSeconds", "notes"],
                      "properties": {
                        "name": { "type": "string" },
                        "sets": { "type": "integer", "minimum": 1 },
                        "repetitions": { "type": ["integer", "null"] },
                        "durationSeconds": { "type": ["integer", "null"] },
                        "restSeconds": { "type": ["integer", "null"] },
                        "notes": { "type": ["string", "null"] }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string Instruction = "You assist a gym Trainer in drafting a routine for professional review. " +
        "Use common exercise names in Spanish. Respect the functional restrictions in the brief. " +
        "Suggest sets and exactly one positive target per exercise: repetitions or durationSeconds. " +
        "Do not give medical advice. Use the requested number of days and reasonable exercises per day. " +
        "The Trainer, not you, decides whether to publish.";

    private readonly Client client;
    private readonly RoutineAiOptions options;
    private readonly ILogger<GeminiRoutineAiProvider> logger;

    /// <summary>Creates an API-key client with a bounded request timeout.</summary>
    public GeminiRoutineAiProvider(RoutineAiOptions options, ILogger<GeminiRoutineAiProvider> logger)
        : this(options, logger, new Client(apiKey: options.ApiKey,
            httpOptions: new HttpOptions { Timeout = checked(options.TimeoutSeconds * 1000) }))
    {
    }

    /// <summary>Allows a transport-isolated SDK client in adapter tests.</summary>
    public GeminiRoutineAiProvider(RoutineAiOptions options, ILogger<GeminiRoutineAiProvider> logger, Client client)
    {
        this.options = options;
        this.logger = logger;
        this.client = client;
    }

    /// <summary>Requests JSON using only the normalized training brief and returns validated response metadata.</summary>
    public async Task<RoutineDraftGeneration> GenerateAsync(RoutineAiBriefRequest brief, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.Models.GenerateContentAsync(
                model: options.Model,
                contents: JsonSerializer.Serialize(new
                {
                    brief.Goal, brief.Level, brief.DaysPerWeek, brief.MinutesPerSession,
                    brief.Equipment, brief.Restrictions
                }),
                config: new GenerateContentConfig
                {
                    SystemInstruction = new Content { Parts = [new Part { Text = Instruction }] },
                    ResponseMimeType = "application/json",
                    ResponseJsonSchema = JsonNode.Parse(Schema),
                    MaxOutputTokens = 4096
                },
                cancellationToken: cancellationToken);

            if (response.Candidates?.FirstOrDefault()?.FinishReason != FinishReason.Stop ||
                string.IsNullOrWhiteSpace(response.Text)) throw new RoutineAiDeclinedException();
            var draft = JsonSerializer.Deserialize<PublishRoutineRequest>(response.Text,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (draft is null) throw new RoutineAiDeclinedException();

            return new RoutineDraftGeneration(draft, "gemini", response.ModelVersion ?? options.Model,
                checked((int?)response.UsageMetadata?.PromptTokenCount),
                checked((int?)response.UsageMetadata?.CandidatesTokenCount));
        }
        catch (JsonException)
        {
            throw new RoutineAiDeclinedException();
        }
        catch (ApiException exception)
        {
            logger.LogWarning("Routine provider failed: {ExceptionType} {ProviderMessage}", exception.GetType().Name, exception.Message);
            throw new RoutineAiUnavailableException();
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning("Routine provider transport failed: {ExceptionType}", exception.GetType().Name);
            throw new RoutineAiUnavailableException();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Routine provider timed out.");
            throw new RoutineAiUnavailableException();
        }
    }

    /// <summary>Releases the SDK client and its underlying HTTP resources.</summary>
    public void Dispose() => client.Dispose();
}
