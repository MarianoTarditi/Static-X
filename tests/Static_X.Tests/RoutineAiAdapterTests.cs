using System.Net;
using System.Reflection;
using System.Text.Json;
using BLL.DTOs.Students;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Static_X.API.Integrations.Ai;
using Xunit;

namespace Static_X.Tests;

public sealed class RoutineAiAdapterTests
{
    [Fact]
    public void Options_UseLocalStrategyWhenDisabled_AndRequireExternalKeyWhenEnabled()
    {
        Assert.Null(RoutineAiOptions.Load(new ConfigurationBuilder().Build()));
        var disabled = Configuration(("RoutineAi:Enabled", "false"));
        Assert.Null(RoutineAiOptions.Load(disabled));
        var missingKey = Configuration(("RoutineAi:Enabled", "true"));
        Assert.Contains("RoutineAi:ApiKey", Assert.Throws<InvalidOperationException>(() => RoutineAiOptions.Load(missingKey)).Message);
        var invalidTimeout = Configuration(("RoutineAi:Enabled", "true"), ("RoutineAi:ApiKey", "test-key"),
            ("RoutineAi:TimeoutSeconds", "0"));
        var failure = Assert.Throws<InvalidOperationException>(() => RoutineAiOptions.Load(invalidTimeout));
        Assert.Contains("RoutineAi:TimeoutSeconds", failure.Message);
        Assert.DoesNotContain("test-key", failure.Message);
        var enabled = RoutineAiOptions.Load(Configuration(("RoutineAi:Enabled", "true"), ("RoutineAi:ApiKey", "test-key")));
        Assert.Equal("gemini-3.8-flash", enabled!.Model);
        Assert.IsAssignableFrom<IRoutineAiProvider>(new GeminiRoutineAiProvider(enabled,
            NullLogger<GeminiRoutineAiProvider>.Instance));
    }

    [Fact]
    public void StructuredSchema_BoundsContentAndForbidsExtraFieldsAtEveryLevel()
    {
        var schema = (string)typeof(GeminiRoutineAiProvider).GetField("Schema", BindingFlags.NonPublic | BindingFlags.Static)!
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Host_RegistersExactlyTheConfiguredGenerationStrategy(bool enabled)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
            .UseSetting("Activation:KeyRingPath", "")
            .UseSetting("RoutineAi:Enabled", enabled.ToString())
            .UseSetting("RoutineAi:ApiKey", enabled ? "test-key" : "")
            .ConfigureServices(services => services.RemoveAll<IHostedService>()));
        using var scope = factory.Services.CreateScope();
        var generator = scope.ServiceProvider.GetRequiredService<IRoutineDraftGenerator>();
        if (enabled)
        {
            Assert.IsType<GeminiRoutineAiProvider>(generator);
            Assert.Same(generator, scope.ServiceProvider.GetRequiredService<IRoutineAiProvider>());
        }
        else
        {
            Assert.IsType<BLL.TemplateRoutineDraftGenerator>(generator);
            Assert.Null(scope.ServiceProvider.GetService<IRoutineAiProvider>());
        }
    }

    [Fact]
    public async Task GeminiAdapter_SendsOnlyMinimizedBriefWithSchema_AndMapsProviderFailure()
    {
        var options = EnabledOptions();
        using var handler = new FakeHandler(HttpStatusCode.ServiceUnavailable,
            "{\"error\":{\"code\":503,\"message\":\"unavailable\",\"status\":\"UNAVAILABLE\"}}");
        using var adapter = CreateAdapter(options, handler);

        await Assert.ThrowsAsync<RoutineAiUnavailableException>(() => adapter.GenerateAsync(new RoutineAiBriefRequest
        {
            Goal = "strength", Level = "beginner", DaysPerWeek = 2, MinutesPerSession = 45,
            Equipment = ["bodyweight"], Restrictions = ["low-impact"],
            AdditionalInstructions = "private diagnosis"
        }, default));

        Assert.NotNull(handler.Body);
        Assert.Contains("gemini-3.8-flash", handler.Path);
        Assert.Contains("responseMimeType", handler.Body);
        Assert.Contains("application/json", handler.Body);
        Assert.Contains("responseJsonSchema", handler.Body);
        Assert.Contains("bodyweight", handler.Body);
        Assert.DoesNotContain("studentId", handler.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("diagnosis", handler.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("test-key", handler.Body);
    }

    [Fact]
    public async Task GeminiAdapter_ParsesStructuredSuccessAndPreservesTokenCounts()
    {
        const string draft = """
            {"expectedRevision":null,"title":"Rutina sugerida","instructions":null,"reviewOn":null,"days":[{"name":"Día 1","instructions":null,"exercises":[{"name":"Caminata suave","sets":2,"repetitions":null,"durationSeconds":45,"restSeconds":60,"notes":null}]}]}
            """;
        var payload = JsonSerializer.Serialize(new
        {
            candidates = new[] { new { content = new { role = "model", parts = new[] { new { text = draft } } }, finishReason = "STOP" } },
            usageMetadata = new { promptTokenCount = 120, candidatesTokenCount = 73 }, modelVersion = "gemini-3.8-flash"
        });
        using var handler = new FakeHandler(HttpStatusCode.OK, payload);
        using var adapter = CreateAdapter(EnabledOptions(), handler);

        var result = await adapter.GenerateAsync(new RoutineAiBriefRequest
        { Goal = "endurance", Level = "beginner", DaysPerWeek = 1, MinutesPerSession = 45 }, default);

        Assert.Equal("gemini", result.Generator);
        Assert.Equal("gemini-3.8-flash", result.Model);
        Assert.Equal(120, result.InputTokens);
        Assert.Equal(73, result.OutputTokens);
        Assert.Equal("Caminata suave", Assert.Single(Assert.Single(result.Draft.Days)!.Exercises)!.Name);
    }

    [Fact]
    public async Task GeminiAdapter_RejectsBlockedOrTruncatedOutput_WithoutTreatingItAsPublishable()
    {
        const string payload = """
            {"candidates":[{"content":{"role":"model","parts":[{"text":"{}"}]},"finishReason":"MAX_TOKENS"}],"usageMetadata":{"promptTokenCount":17,"candidatesTokenCount":9}}
            """;
        using var handler = new FakeHandler(HttpStatusCode.OK, payload);
        using var adapter = CreateAdapter(EnabledOptions(), handler);
        await Assert.ThrowsAsync<RoutineAiDeclinedException>(() => adapter.GenerateAsync(new RoutineAiBriefRequest
        { Goal = "strength", Level = "beginner", DaysPerWeek = 1, MinutesPerSession = 45 }, default));
    }

    private static RoutineAiOptions EnabledOptions() => RoutineAiOptions.Load(Configuration(
        ("RoutineAi:Enabled", "true"), ("RoutineAi:ApiKey", "test-key")))!;

    private static IConfiguration Configuration(params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.ToDictionary(item => item.Key, item => (string?)item.Value)).Build();

    private static GeminiRoutineAiProvider CreateAdapter(RoutineAiOptions options, FakeHandler handler)
    {
        var client = new Client(apiKey: options.ApiKey,
            clientOptions: new ClientOptions { HttpClientFactory = () => new HttpClient(handler, disposeHandler: false) });
        return new GeminiRoutineAiProvider(options, NullLogger<GeminiRoutineAiProvider>.Instance, client);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode status;
        private readonly string payload;

        public FakeHandler(HttpStatusCode status, string payload)
        {
            this.status = status;
            this.payload = payload;
        }

        public string? Body { get; private set; }
        public string? Path { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri?.AbsolutePath;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
            };
        }
    }
}
