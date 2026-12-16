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

    private sealed class FakeHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("{\"type\":\"error\",\"error\":{\"type\":\"api_error\",\"message\":\"unavailable\"}}")
            };
        }
    }
}
