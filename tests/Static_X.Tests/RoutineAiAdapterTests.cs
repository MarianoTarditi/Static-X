using System.Reflection;
using System.Text.Json;
using Anthropic;
using Anthropic.Core;
using BLL.DTOs.Students;
using BLL.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Static_X.API.Integrations.Ai;
using Xunit;

namespace Static_X.Tests;

public sealed class RoutineAiAdapterTests
{
    [Fact]
    public void Options_KeepLocalStrategyOffAndValidateEnabledSettingsWithoutEchoingSecrets()
    {
        Assert.Null(RoutineAiOptions.Load(new ConfigurationBuilder().Build()));
        var disabled = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["RoutineAi:Enabled"] = "false" }).Build();
        Assert.Null(RoutineAiOptions.Load(disabled));
        var invalid = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["RoutineAi:Enabled"] = "true", ["RoutineAi:ApiKey"] = "secret", ["RoutineAi:TimeoutSeconds"] = "0" }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => RoutineAiOptions.Load(invalid));
        Assert.Contains("RoutineAi:TimeoutSeconds", error.Message);
        Assert.DoesNotContain("secret", error.Message);
        var valid = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["RoutineAi:Enabled"] = "true", ["RoutineAi:ApiKey"] = "secret" }).Build();
        Assert.Equal("claude-haiku-5-5", RoutineAiOptions.Load(valid)!.Model);
    }

    [Fact]
    public void StructuredSchema_BoundsContentAndForbidsExtraFieldsAtEveryLevel()
    {
        var schema = (string)typeof(ClaudeRoutineDraftGenerator).GetField("Schema", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetRawConstantValue()!;
        using var document = JsonDocument.Parse(schema);
        var root = document.RootElement;
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        var days = root.GetProperty("properties").GetProperty("days");
        Assert.Equal(31, days.GetProperty("maxItems").GetInt32());
        var day = days.GetProperty("items");
        Assert.False(day.GetProperty("additionalProperties").GetBoolean());
        var exercises = day.GetProperty("properties").GetProperty("exercises");
        Assert.Equal(50, exercises.GetProperty("maxItems").GetInt32());
        var exercise = exercises.GetProperty("items");
        Assert.False(exercise.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(1, exercise.GetProperty("properties").GetProperty("sets").GetProperty("minimum").GetInt32());
    }

    [Fact]
    public async Task ClaudeAdapter_SendsOnlyMinimizedBriefWithStructuredOutputAndMapsProviderFailure()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["RoutineAi:Enabled"] = "true", ["RoutineAi:ApiKey"] = "test-key" }).Build();
        var options = RoutineAiOptions.Load(settings)!;
        using var handler = new FakeHandler();
        var client = new AnthropicClient(new ClientOptions { ApiKey = "test-key", MaxRetries = 0,
            HttpClient = new HttpClient(handler), Timeout = TimeSpan.FromSeconds(75) });
        var adapter = new ClaudeRoutineDraftGenerator(options, NullLogger<ClaudeRoutineDraftGenerator>.Instance, client);

        await Assert.ThrowsAsync<RoutineAiUnavailableException>(() => adapter.GenerateAsync(new RoutineAiBriefRequest
        {
            Goal = "strength", Level = "beginner", DaysPerWeek = 2, MinutesPerSession = 45,
            Equipment = ["bodyweight"], Restrictions = ["low-impact"]
        }, default));

        Assert.NotNull(handler.Body);
        Assert.Contains("claude-haiku-5-5", handler.Body);
        Assert.Contains("output_config", handler.Body);
        Assert.Contains("json_schema", handler.Body);
        Assert.DoesNotContain("studentId", handler.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("diagnosis", handler.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("test-key", handler.Body);
    }

    [Fact]
    public async Task ClaudeAdapter_ParsesStructuredSuccessAndPreservesTokenCounts()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["RoutineAi:Enabled"] = "true", ["RoutineAi:ApiKey"] = "test-key" }).Build();
        const string draft = """
            {"expectedRevision":null,"title":"Rutina sugerida","instructions":null,"reviewOn":null,"days":[{"name":"Día 1","instructions":null,"exercises":[{"name":"Caminata suave","sets":2,"repetitions":null,"durationSeconds":45,"restSeconds":60,"notes":null}]}]}
            """;
        var payload = JsonSerializer.Serialize(new
        {
            id = "msg_test", type = "message", role = "assistant", model = "claude-haiku-5-5",
            content = new[] { new { type = "text", text = draft } }, stop_reason = "end_turn", stop_sequence = (string?)null,
            usage = new { input_tokens = 120, output_tokens = 73 }
        });
        using var handler = new FakeHandler(System.Net.HttpStatusCode.OK, payload);
        var client = new AnthropicClient(new ClientOptions { ApiKey = "test-key", MaxRetries = 0,
            HttpClient = new HttpClient(handler), Timeout = TimeSpan.FromSeconds(75) });
        var adapter = new ClaudeRoutineDraftGenerator(RoutineAiOptions.Load(settings)!,
            NullLogger<ClaudeRoutineDraftGenerator>.Instance, client);

        var result = await adapter.GenerateAsync(new RoutineAiBriefRequest
        { Goal = "endurance", Level = "beginner", DaysPerWeek = 1, MinutesPerSession = 45 }, default);

        Assert.Equal("claude", result.Generator);
        Assert.Equal("claude-haiku-5-5", result.Model);
        Assert.Equal(120, result.InputTokens);
        Assert.Equal(73, result.OutputTokens);
        Assert.Equal("Caminata suave", Assert.Single(Assert.Single(result.Draft.Days)!.Exercises)!.Name);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly System.Net.HttpStatusCode status;
        private readonly string payload;
        public FakeHandler(System.Net.HttpStatusCode status = System.Net.HttpStatusCode.ServiceUnavailable, string? payload = null)
        {
            this.status = status;
            this.payload = payload ?? "{\"type\":\"error\",\"error\":{\"type\":\"api_error\",\"message\":\"unavailable\"}}";
        }
        public string? Body { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(payload)
            };
        }
    }
}
