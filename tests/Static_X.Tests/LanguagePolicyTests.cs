using System.Reflection;
using System.Text.Json;
using BLL.DTOs.Accounts;
using Resend;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed class LanguagePolicyTests
{
    [Fact]
    public void RecoveryAcknowledgment_IsSpanishAndPreservesTheAntienumerationContract()
    {
        var body = JsonSerializer.SerializeToElement(new ForgotPasswordResponse(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(new[] { "message" }, body.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Si existe una cuenta que cumple los requisitos, se enviarán instrucciones para restablecer la contraseña.", body.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData(false, "Activá tu cuenta de Static-X", "Te invitaron a usar Static-X.")]
    [InlineData(true, "Restablecé tu contraseña de Static-X", "El enlace vence en 30 minutos y sirve una sola vez.")]
    public async Task EmailAdapters_LocalizeOnlyHumanContentAndPreserveTransportArguments(bool recovery, string subject, string text)
    {
        var transport = DispatchProxy.Create<IResend, RecordingTransport>();
        var recording = (RecordingTransport)(object)transport;
        using var cancellation = new CancellationTokenSource();
        const string link = "https://example.invalid/activate#activation=USER-TOKEN";
        await Assert.ThrowsAsync<OperationCanceledException>(() => recovery
            ? new ResendPasswordRecoveryEmailSender(transport).SendAsync("machine-key", "Static-X <from@example.test>", "User.Name@example.test", link, null, cancellation.Token)
            : new ResendActivationEmailSender(transport).SendAsync("machine-key", "Static-X <from@example.test>", "User.Name@example.test", link, null, null, cancellation.Token));
        Assert.Equal(1, recording.Calls);
        Assert.Equal("machine-key", recording.Arguments![0]);
        var message = Assert.IsType<EmailMessage>(recording.Arguments[1]);
        Assert.Equal(subject, message.Subject);
        Assert.Contains(text, message.TextBody);
        Assert.Contains(link, message.TextBody);
        Assert.Contains(link, message.HtmlBody);
        Assert.Equal(cancellation.Token, recording.Arguments[2]);
    }

    public class RecordingTransport : DispatchProxy
    {
        public int Calls { get; private set; }
        public object?[]? Arguments { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            Arguments = args;
            throw new OperationCanceledException("Test transport prevents external delivery.");
        }
    }
}
