using System.Reflection;
using Resend;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed class EmailLayoutTests
{
    private const string Link = "https://app.example.invalid/activate#activation=TOKEN&x=1";

    public static TheoryData<string> Kinds => new() { "activation", "password-recovery", "login-email-change" };

    private static EmailContent Build(string kind, bool named = false) => kind switch
    {
        "activation" => named ? StaticXEmails.Activation(Link, "Lucía Fernández", "Fénix Gym") : StaticXEmails.Activation(Link),
        "password-recovery" => named ? StaticXEmails.PasswordRecovery(Link, "Lucía Fernández") : StaticXEmails.PasswordRecovery(Link),
        _ => named ? StaticXEmails.LoginEmailChange("483920", "Lucía Fernández") : StaticXEmails.LoginEmailChange("483920"),
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryEmail_GreetsGenericallyWithoutNameOrGym(string kind)
    {
        var content = Build(kind);
        var html = EmailLayout.RenderHtml(content);
        var text = EmailLayout.RenderText(content);
        Assert.Contains(">Hola:</p>", html);
        Assert.Contains("\nHola:\n", text);
        Assert.Contains("\n--\nStatic-X · Gestión de gimnasios\n", text);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryEmail_GreetsByNameAndShowsGymOnlyForInvitations(string kind)
    {
        var content = Build(kind, named: true);
        var html = EmailLayout.RenderHtml(content);
        var text = EmailLayout.RenderText(content);
        Assert.Contains("Hola, Lucía Fernández:", html);
        Assert.Contains("Hola, Lucía Fernández:", text);
        if (kind == "activation")
        {
            Assert.Contains("Fénix Gym</strong> · Static-X · Gestión de gimnasios", html);
            Assert.Contains("--\nFénix Gym · Static-X · Gestión de gimnasios\n", text);
        }
        else Assert.DoesNotContain("Fénix", html);
    }

    [Fact]
    public void SenderNames_AreHtmlEncoded()
    {
        var html = EmailLayout.RenderHtml(StaticXEmails.Activation(Link, "<b>Ana</b> & Co", "<Gym> & \"X\""));
        Assert.Contains("Hola, &lt;b&gt;Ana&lt;/b&gt; &amp; Co:", html);
        Assert.Contains("&lt;Gym&gt; &amp; &quot;X&quot;", html);
        Assert.DoesNotContain("<b>Ana", html);
        Assert.Contains("Hola, &lt;b&gt;Ana&lt;/b&gt;:", EmailLayout.RenderHtml(StaticXEmails.PasswordRecovery(Link, "<b>Ana</b>")));
        Assert.Contains("Hola, &lt;b&gt;Ana&lt;/b&gt;:", EmailLayout.RenderHtml(StaticXEmails.LoginEmailChange("1", "<b>Ana</b>")));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryEmail_RendersThroughTheSharedLayoutWithTextAlternative(string kind)
    {
        var content = Build(kind);
        var html = EmailLayout.RenderHtml(content);
        var text = EmailLayout.RenderText(content);
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("max-width:600px", html);
        Assert.Contains(">Static-X</td>", html);
        Assert.Contains("#2a1650", html);
        Assert.Contains(EmailLayout.AutomaticNotice, html);
        Assert.Contains(EmailLayout.AutomaticNotice, text);
        Assert.Contains(content.Title, text);
        Assert.DoesNotContain("<link", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<style", html);
        Assert.DoesNotContain("italic", html);
        Assert.DoesNotContain("<em", html);
        Assert.DoesNotContain("<i>", html);
        if (kind == "login-email-change")
        {
            Assert.Contains(">483920</td>", html);
            Assert.Contains("Código: 483920", text);
        }
        else
        {
            var encoded = Link.Replace("&", "&amp;");
            Assert.Contains("href=\"" + encoded + "\"", html);
            Assert.Contains("¿El botón no funciona?", html);
            Assert.Contains(Link, text);
        }
    }

    [Fact]
    public void DynamicValues_AreHtmlEncoded()
    {
        var content = new EmailContent("<b>s</b>", "<p>", "<script>alert(1)</script>", new[] { "<img src=x onerror=alert(1)>" },
            "Ir", "https://example.invalid/?q=\"><script>", code: "<i>1</i>", recipientName: "<b>Lucía</b>", gymName: "Fénix & <Co>");
        var html = EmailLayout.RenderHtml(content);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("<i>", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("Hola, &lt;b&gt;Lucía&lt;/b&gt;:", html);
        Assert.Contains("Fénix &amp; &lt;Co&gt;", html);
        Assert.Contains("Fénix & <Co>", EmailLayout.RenderText(content));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.invalid/file")]
    [InlineData("/relative")]
    public void ActionUrl_AcceptsOnlyAbsoluteHttp(string url) =>
        Assert.Throws<ArgumentException>(() => new EmailContent("s", "p", "t", Array.Empty<string>(), "Ir", url));

    [Fact]
    public async Task Senders_SendMultipartHtmlAndText()
    {
        var transport = DispatchProxy.Create<IResend, LanguagePolicyTests.RecordingTransport>();
        var recording = (LanguagePolicyTests.RecordingTransport)(object)transport;
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new ResendActivationEmailSender(transport).SendAsync("k", "from@example.test", "to@example.test", Link, null, null, default));
        var message = Assert.IsType<EmailMessage>(recording.Arguments![1]);
        Assert.Equal("Activá tu cuenta de Static-X", message.Subject);
        Assert.Contains("Activar cuenta", message.HtmlBody);
        Assert.Contains(Link, message.TextBody);
    }

    /// <summary>Writes HTML and text previews when STATICX_EMAIL_PREVIEW_DIR is set; never sends anything.</summary>
    [Fact]
    public void WritePreviews_WhenRequested()
    {
        var directory = Environment.GetEnvironmentVariable("STATICX_EMAIL_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        foreach (var kind in new[] { "activation", "password-recovery", "login-email-change" })
        {
            var content = Build(kind, named: true);
            File.WriteAllText(Path.Combine(directory, kind + ".html"), EmailLayout.RenderHtml(content));
            File.WriteAllText(Path.Combine(directory, kind + ".txt"), "Asunto: " + content.Subject + "\n\n" + EmailLayout.RenderText(content));
        }
    }
}
