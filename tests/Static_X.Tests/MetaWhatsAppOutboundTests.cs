using System.Net;
using System.Text;
using System.Text.Json;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed class MetaWhatsAppOutboundTests
{
    private const string Token = "synthetic-token-not-a-credential";
    private const string Recipient = "+9990000000001";

    private static MetaWhatsAppOutboundClient Client(FakeHandler handler, TimeSpan? timeout = null) =>
        new("v23.0", "222", "cupo_disponible", "es_AR", handler, timeout);

    [Fact]
    public async Task Send_UsesFixedOriginBearerAndSpanishTemplate_ReturnsAcceptanceOnly()
    {
        using var handler = new FakeHandler(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://graph.facebook.com/v23.0/222/messages", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Assert.Equal(Token, request.Headers.Authorization.Parameter);
            Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
            using var body = JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
            var root = body.RootElement;
            Assert.Equal("whatsapp", root.GetProperty("messaging_product").GetString());
            Assert.Equal("9990000000001", root.GetProperty("to").GetString());
            Assert.Equal("template", root.GetProperty("type").GetString());
            var template = root.GetProperty("template");
            Assert.Equal("cupo_disponible", template.GetProperty("name").GetString());
            Assert.Equal("es_AR", template.GetProperty("language").GetProperty("code").GetString());
            Assert.False(root.TryGetProperty("text", out _));
            return Response(200, "{\"messages\":[{\"id\":\"wamid.synthetic\"}]}");
        });
        using var client = Client(handler);
        var result = await client.SendAsync(Token, Recipient);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Accepted, result.Outcome);
        Assert.Equal("wamid.synthetic", result.MessageId);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    public async Task Send_ClientRejection_IsSafeAndNeverRetried(int status)
    {
        using var handler = new FakeHandler((_, _) => Task.FromResult(Response(status, "secret raw provider details")));
        using var client = Client(handler);
        var result = await client.SendAsync(Token, Recipient);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Rejected, result.Outcome);
        Assert.Null(result.MessageId);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(400, MetaWhatsAppOutboundOutcome.Rejected, MetaWhatsAppOutboundOutcome.Rejected)]
    [InlineData(401, MetaWhatsAppOutboundOutcome.Rejected, MetaWhatsAppOutboundOutcome.ProviderUnavailable)]
    [InlineData(403, MetaWhatsAppOutboundOutcome.Rejected, MetaWhatsAppOutboundOutcome.ProviderUnavailable)]
    [InlineData(404, MetaWhatsAppOutboundOutcome.Rejected, MetaWhatsAppOutboundOutcome.Rejected)]
    [InlineData(408, MetaWhatsAppOutboundOutcome.Ambiguous, MetaWhatsAppOutboundOutcome.Ambiguous)]
    [InlineData(429, MetaWhatsAppOutboundOutcome.Rejected, MetaWhatsAppOutboundOutcome.ProviderUnavailable)]
    [InlineData(500, MetaWhatsAppOutboundOutcome.Ambiguous, MetaWhatsAppOutboundOutcome.Ambiguous)]
    public async Task Send_ProviderUnavailableIsReportedOnlyForFeeReminders(int status, MetaWhatsAppOutboundOutcome waitlist,
        MetaWhatsAppOutboundOutcome feeReminder)
    {
        using var handler = new FakeHandler((_, _) => Task.FromResult(Response(status, "secret raw provider details")));
        using var client = Client(handler);

        var legacy = await client.SendAsync(Token, Recipient);
        var correlated = await client.SendCorrelatedAsync(Token, Recipient, Guid.NewGuid(), default);
        var reminder = await client.SendFeeReminderAsync(Token, Recipient, Guid.NewGuid(), default);

        Assert.Equal((waitlist, waitlist), (legacy.Outcome, correlated.Outcome));
        Assert.Equal((int?)null, legacy.StatusCode ?? correlated.StatusCode);
        Assert.Equal(feeReminder, reminder.Outcome);
        Assert.Equal(feeReminder == MetaWhatsAppOutboundOutcome.ProviderUnavailable ? status : null, reminder.StatusCode);
        Assert.Null(reminder.MessageId);
        Assert.Equal(3, handler.Calls);
    }

    [Theory]
    [InlineData(408)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task Send_UncertainStatus_IsAmbiguousEvenWithMessageId(int status)
    {
        using var handler = new FakeHandler((_, _) => Task.FromResult(Response(status, "{\"messages\":[{\"id\":\"wamid.synthetic\"}]}")));
        using var client = Client(handler);
        var result = await client.SendAsync(Token, Recipient);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Ambiguous, result.Outcome);
        Assert.Null(result.MessageId);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public async Task Send_UnusableSuccess_IsAmbiguous(int scenario)
    {
        var body = scenario switch
        {
            0 => "",
            1 => "not json",
            2 => "{}",
            3 => "{\"messages\":[]}",
            4 => "{\"messages\":[{\"id\":\" \"}]}",
            5 => "{\"messages\":[{\"id\":123}]}",
            6 => "{\"messages\":[{\"id\":\"one\",\"id\":\"two\"}]}",
            7 => "{\"messages\":[{\"id\":\"one\"},{\"id\":\"two\"}]}",
            8 => "{\"error\":{},\"messages\":[{\"id\":\"one\"}]}",
            9 => "{\"messages\":[{\"id\":\"" + new string('x', 513) + "\"}]}",
            10 => "{\"messages\":[{\"id\":\"one\"}],\"extra\":" + new string('[', 20) + "0" + new string(']', 20) + "}",
            _ => "{\"messages\":{\"id\":\"one\"}}"
        };
        using var handler = new FakeHandler((_, _) => Task.FromResult(Response(200, body)));
        using var client = Client(handler);
        var result = await client.SendAsync(Token, Recipient);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Ambiguous, result.Outcome);
        Assert.Null(result.MessageId);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Send_Redirect_IsNotFollowedAndCannotForwardCredentials()
    {
        using var handler = new FakeHandler((_, _) =>
        {
            var response = Response(307, "");
            response.Headers.Location = new Uri("https://untrusted.invalid/capture");
            return Task.FromResult(response);
        });
        using var client = Client(handler);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.False(handler.UseProxy);
        var result = await client.SendAsync(Token, Recipient);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Ambiguous, result.Outcome);
        Assert.Null(result.MessageId);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Send_TransportFailure_IsAmbiguousWithoutRetryOrExceptionLeak(int scenario)
    {
        using var handler = new FakeHandler((_, _) => throw (scenario switch
        {
            0 => new HttpRequestException("synthetic secret and recipient"),
            1 => new IOException("synthetic raw response"),
            _ => (Exception)new TaskCanceledException("synthetic timeout")
        }));
        using var client = Client(handler);
        var result = await client.SendAsync(Token, Recipient);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Ambiguous, result.Outcome);
        Assert.Null(result.MessageId);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Send_PreCancelled_DoesNotInvokeTransport()
    {
        using var handler = new FakeHandler((_, _) => throw new InvalidOperationException("Must not send."));
        using var client = Client(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(Token, Recipient, cts.Token));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Send_CallerCancellationDuringSend_PropagatesWithoutRetry()
    {
        using var cts = new CancellationTokenSource();
        using var handler = new FakeHandler((_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Unreachable.");
        });
        using var client = Client(handler);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(Token, Recipient, cts.Token));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Send_TimeoutIncludesResponseBody_IsAmbiguousAndCancelsRead()
    {
        using var stream = new BlockingStream();
        using var handler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(stream)
        }));
        using var client = Client(handler, TimeSpan.FromSeconds(1));
        var result = await client.SendAsync(Token, Recipient).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(MetaWhatsAppOutboundOutcome.Ambiguous, result.Outcome);
        Assert.True(stream.ReadCancelled);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Send_TimeoutBeforeHeaders_IsAmbiguousWithoutRetry()
    {
        var cancelled = false;
        using var handler = new FakeHandler(async (_, ct) =>
        {
            try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
            catch (OperationCanceledException) { cancelled = true; throw; }
            throw new InvalidOperationException("Unreachable.");
        });
        using var client = Client(handler, TimeSpan.FromMilliseconds(100));
        var result = await client.SendAsync(Token, Recipient).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(MetaWhatsAppOutboundOutcome.Ambiguous, result.Outcome);
        Assert.True(cancelled);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Send_ExactBodyLimitAndMessageIdLimit_AcceptsWithoutStoringPreviousRecipientOrToken()
    {
        var messageId = new string('x', 512);
        var envelope = "{\"messages\":[{\"id\":\"" + messageId + "\"}]}";
        var body = envelope.PadRight(16384);
        var observed = new List<(string?, string?)>();
        using var handler = new FakeHandler(async (request, ct) =>
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            observed.Add((request.Headers.Authorization!.Parameter, document.RootElement.GetProperty("to").GetString()));
            return Response(200, body);
        });
        using var client = Client(handler);
        var first = await client.SendAsync(Token, Recipient);
        var second = await client.SendAsync("second-synthetic-token", "+9990000000002");
        Assert.Equal(MetaWhatsAppOutboundOutcome.Accepted, first.Outcome);
        Assert.Equal(messageId, first.MessageId);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Accepted, second.Outcome);
        Assert.Equal(messageId, second.MessageId);
        Assert.Equal(new (string?, string?)[] { (Token, "9990000000001"), ("second-synthetic-token", "9990000000002") }, observed);
        Assert.Equal(2, handler.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Send_OversizedBody_IsBoundedWithOrWithoutContentLength(bool declaredLength)
    {
        using var stream = new CountingStream(Encoding.UTF8.GetBytes(new string(' ', 20000)));
        using var handler = new FakeHandler((_, _) =>
        {
            var content = new StreamContent(stream);
            if (declaredLength) content.Headers.ContentLength = 20000;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        using var client = Client(handler);
        var result = await client.SendAsync(Token, Recipient);
        Assert.Equal(MetaWhatsAppOutboundOutcome.Ambiguous, result.Outcome);
        Assert.Null(result.MessageId);
        Assert.True(stream.BytesRead <= 16385);
        Assert.Equal(1, handler.Calls);
        if (!declaredLength) Assert.Equal(16385, stream.BytesRead);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void Constructor_RejectsUnsafePathLanguageTemplateAndTimeout(int scenario)
    {
        using var handler = new FakeHandler((_, _) => throw new InvalidOperationException("Must not send."));
        Assert.ThrowsAny<ArgumentException>(() => new MetaWhatsAppOutboundClient(
            scenario == 0 ? "v23.0/../../other" : scenario == 6 ? "" : "v23.0",
            scenario == 1 ? "222?redirect=other" : scenario == 7 ? "" : "222",
            scenario == 2 ? "Invalid Template" : scenario == 8 ? new string('x', 513) : "cupo_disponible",
            scenario == 3 ? "en_US" : scenario == 9 ? "es_AR\n" : "es_AR", handler,
            scenario == 4 ? TimeSpan.Zero : scenario == 5 ? TimeSpan.FromSeconds(31) : null));
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Send_InvalidRecipientOrCredential_FailsBeforeTransport(int scenario)
    {
        using var handler = new FakeHandler((_, _) => throw new InvalidOperationException("Must not send."));
        using var client = Client(handler);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.SendAsync(
            scenario == 0 ? "" : scenario == 1 ? "bad\r\nheader" : Token,
            scenario == 2 ? "https://untrusted.invalid" : scenario == 3 ? "+0123" : Recipient));
        Assert.Equal(0, handler.Calls);
    }

    private static HttpResponseMessage Response(int status, string body) => new((HttpStatusCode)status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    // This handler never delegates to base.SendAsync and cannot open a network connection.
    private sealed class FakeHandler : HttpClientHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond;
        public int Calls { get; private set; }
        public FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        {
            this.respond = respond;
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return respond(request, cancellationToken);
        }
    }

    private sealed class BlockingStream : CountingStream
    {
        public bool ReadCancelled { get; private set; }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
            catch (OperationCanceledException) { ReadCancelled = true; throw; }
            return 0;
        }
    }

    private class CountingStream : System.IO.MemoryStream
    {
        public int BytesRead { get; private set; }
        public override bool CanSeek => false;
        public CountingStream() { }
        public CountingStream(byte[] bytes) : base(bytes) { }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await base.ReadAsync(buffer, cancellationToken);
            BytesRead += count;
            return count;
        }
    }
}
