using System.Text;

namespace Static_X.API.Integrations;

/// <summary>Renders the shared Static-X email layout as client-safe inline HTML and as plain text.</summary>
public static class EmailLayout
{
    // Design-system tokens translated to inline values (tokens.css, light theme).
    private const string Background = "#f5f4f8";   // --neutral-50
    private const string Surface = "#ffffff";      // --neutral-0
    private const string Border = "#e4e1ec";       // --neutral-200
    private const string Text = "#16121f";         // --neutral-900
    private const string TextStrong = "#2a1650";   // --violet-800
    private const string TextMuted = "#6b6478";    // --neutral-500
    private const string Primary = "#5b34a8";      // --violet-600
    private const string Selected = "#eee7fb";     // --violet-100
    private const string Brand = "#1e0f3d";        // --violet-900
    private const string Radius = "8px";           // --radius-md
    private const string Font = "'Segoe UI', Roboto, Helvetica, Arial, sans-serif";

    /// <summary>Automatic-message notice repeated in both renderings.</summary>
    public const string AutomaticNotice = "Este es un correo automático de Static-X. No lo respondas: nadie lee esta casilla.";

    /// <summary>Renders the table-based HTML body with inline styles and encoded dynamic values.</summary>
    public static string RenderHtml(EmailContent content)
    {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html><html lang=\"es-AR\"><head><meta charset=\"utf-8\">")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
            .Append("<meta name=\"color-scheme\" content=\"light\"><meta name=\"supported-color-schemes\" content=\"light\">")
            .Append("<title>").Append(E(content.Subject)).Append("</title></head>")
            .Append("<body style=\"margin:0;padding:0;background-color:").Append(Background).Append(";\">")
            .Append("<div style=\"display:none;max-height:0;overflow:hidden;mso-hide:all;font-size:1px;line-height:1px;color:").Append(Background).Append(";\">")
            .Append(E(content.Preheader)).Append("</div>")
            .Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background-color:").Append(Background).Append(";\">")
            .Append("<tr><td align=\"center\" style=\"padding:32px 16px;\">")
            .Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"max-width:600px;width:100%;\">");

        // Header: text wordmark on the brand surface, so no remote image is required.
        html.Append("<tr><td style=\"background-color:").Append(Brand).Append(";border-radius:").Append(Radius).Append(' ').Append(Radius)
            .Append(" 0 0;padding:20px 32px;font-family:").Append(Font).Append(";font-size:22px;font-weight:700;line-height:1.2;color:#ffffff;\">")
            .Append("Static-X</td></tr>");

        html.Append("<tr><td style=\"background-color:").Append(Surface).Append(";border:1px solid ").Append(Border)
            .Append(";border-top:0;border-radius:0 0 ").Append(Radius).Append(' ').Append(Radius).Append(";padding:32px;font-family:").Append(Font)
            .Append(";color:").Append(Text).Append(";\">");
        html.Append("<h1 style=\"margin:0 0 16px;font-family:").Append(Font).Append(";font-size:26px;line-height:1.25;font-weight:700;color:")
            .Append(TextStrong).Append(";\">").Append(E(content.Title)).Append("</h1>");
        html.Append(Paragraph(Greeting(content)));
        foreach (var paragraph in content.Paragraphs) html.Append(Paragraph(paragraph));

        if (content.ActionUrl is not null)
        {
            var url = E(content.ActionUrl);
            html.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:24px 0;\"><tr>")
                .Append("<td align=\"center\" bgcolor=\"").Append(Primary).Append("\" style=\"border-radius:").Append(Radius).Append(";background-color:").Append(Primary).Append(";\">")
                .Append("<a href=\"").Append(url).Append("\" target=\"_blank\" rel=\"noopener\" style=\"display:inline-block;padding:14px 28px;font-family:").Append(Font)
                .Append(";font-size:16px;font-weight:600;line-height:1.2;color:#ffffff;text-decoration:none;border-radius:").Append(Radius).Append(";\">")
                .Append(E(content.ActionLabel!)).Append("</a></td></tr></table>");
            html.Append("<p style=\"margin:0 0 16px;font-size:13px;line-height:1.6;color:").Append(TextMuted).Append(";\">")
                .Append("¿El botón no funciona? Copiá y pegá este enlace en tu navegador:<br>")
                .Append("<a href=\"").Append(url).Append("\" target=\"_blank\" rel=\"noopener\" style=\"color:").Append(Primary)
                .Append(";text-decoration:underline;word-break:break-all;\">").Append(url).Append("</a></p>");
        }

        if (content.Code is not null)
        {
            html.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:24px 0;\"><tr>")
                .Append("<td style=\"background-color:").Append(Selected).Append(";border-radius:").Append(Radius).Append(";padding:16px 24px;")
                .Append("font-family:Consolas, 'Courier New', monospace;font-size:28px;font-weight:700;letter-spacing:4px;color:").Append(TextStrong).Append(";\">")
                .Append(E(content.Code)).Append("</td></tr></table>");
        }

        foreach (var paragraph in content.Closing) html.Append(Paragraph(paragraph));
        html.Append("</td></tr>");

        html.Append("<tr><td style=\"padding:24px 32px 0;font-family:").Append(Font).Append(";font-size:12px;line-height:1.6;color:").Append(TextMuted)
            .Append(";text-align:center;\">");
        if (content.GymName is not null) html.Append("<strong style=\"color:").Append(Text).Append(";\">").Append(E(content.GymName)).Append("</strong><br>");
        html.Append("Static-X · Gestión de gimnasios<br>").Append(E(AutomaticNotice)).Append("</td></tr>");
        html.Append("</table></td></tr></table></body></html>");
        return html.ToString();
    }

    /// <summary>Renders the plain-text alternative with the same content and the raw fallback link.</summary>
    public static string RenderText(EmailContent content)
    {
        var text = new StringBuilder();
        text.Append("STATIC-X\n\n").Append(content.Title).Append("\n\n").Append(Greeting(content)).Append("\n\n");
        foreach (var paragraph in content.Paragraphs) text.Append(paragraph).Append("\n\n");
        if (content.ActionUrl is not null) text.Append(content.ActionLabel).Append(":\n").Append(content.ActionUrl).Append("\n\n");
        if (content.Code is not null) text.Append("Código: ").Append(content.Code).Append("\n\n");
        foreach (var paragraph in content.Closing) text.Append(paragraph).Append("\n\n");
        text.Append("--\n");
        if (content.GymName is not null) text.Append(content.GymName).Append('\n');
        text.Append("Static-X · Gestión de gimnasios\n").Append(AutomaticNotice).Append('\n');
        return text.ToString();
    }

    /// <summary>Builds the greeting, personalized only when a recipient name is known.</summary>
    private static string Greeting(EmailContent content) =>
        content.RecipientName is null ? "Hola:" : "Hola, " + content.RecipientName + ":";

    /// <summary>Renders one encoded body paragraph.</summary>
    private static string Paragraph(string value) =>
        "<p style=\"margin:0 0 16px;font-size:16px;line-height:1.6;color:" + Text + ";\">" + E(value) + "</p>";

    /// <summary>HTML-encodes markup-significant characters of a dynamic value, keeping UTF-8 letters readable.</summary>
    private static string E(string value) => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        .Replace("\"", "&quot;").Replace("'", "&#39;");
}
