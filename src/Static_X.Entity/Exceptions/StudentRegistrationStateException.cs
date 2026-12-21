namespace Entity;

/// <summary>Signals that a ficha state change does not apply to the ficha's registration segment.</summary>
public sealed class StudentRegistrationStateException : InvalidOperationException
{
    /// <summary>Creates the exception for a registered or never-registered ficha.</summary>
    public StudentRegistrationStateException(bool registered)
        : base(registered ? "A registered student's ficha cannot be deactivated." : "Only a registered student can be unenrolled.")
    {
        Registered = registered;
    }

    /// <summary>Whether the ficha belongs to a registered student.</summary>
    public bool Registered { get; }
}
