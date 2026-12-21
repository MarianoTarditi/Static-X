namespace Static_X.API.Integrations;

/// <summary>Spanish content of every transactional email the backend sends, rendered through <see cref="EmailLayout"/>.</summary>
public static class StaticXEmails
{
    /// <summary>Invitation, invitation resend and gym administrator onboarding share this activation message.</summary>
    public static EmailContent Activation(string link, string? recipientName = null, string? gymName = null) => new(
        "Activá tu cuenta de Static-X",
        "Creá tu contraseña para empezar a usar Static-X.",
        "Activá tu cuenta.",
        new[] { "Te invitaron a usar Static-X. Para entrar, creá tu contraseña desde el botón de abajo." },
        "Activar cuenta", link,
        closing: new[] { "El enlace sirve una sola vez y vence 24 horas después de enviado. Si ya tenés cuenta en Static-X, iniciá sesión para aceptar la invitación.",
            "Si no esperabas esta invitación, ignorá este correo." },
        recipientName: recipientName, gymName: gymName);

    /// <summary>Password recovery message carrying the reset link.</summary>
    public static EmailContent PasswordRecovery(string link, string? recipientName = null) => new(
        "Restablecé tu contraseña de Static-X",
        "Creá una contraseña nueva. El enlace vence en 30 minutos.",
        "Restablecé tu contraseña.",
        new[] { "Recibimos un pedido para restablecer la contraseña de tu cuenta de Static-X." },
        "Crear contraseña nueva", link,
        closing: new[] { "El enlace vence en 30 minutos y sirve una sola vez.",
            "Si no lo pediste, ignorá este correo: tu contraseña actual sigue funcionando." },
        recipientName: recipientName);

    /// <summary>Login email change confirmation carrying the verification code.</summary>
    public static EmailContent LoginEmailChange(string code, string? recipientName = null) => new(
        "Confirmá tu nuevo correo en Static-X",
        "Tu código para confirmar el nuevo correo de inicio de sesión.",
        "Confirmá tu nuevo correo.",
        new[] { "Pegá este código en Cuenta → Correo de inicio de sesión para confirmar el cambio." },
        code: code,
        closing: new[] { "El código vence en 30 minutos.", "Si no pediste el cambio, ignorá este mensaje." },
        recipientName: recipientName);
}
