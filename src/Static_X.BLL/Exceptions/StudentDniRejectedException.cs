namespace BLL.Exceptions;

/// <summary>Signals a missing or malformed DNI on ficha creation without carrying the submitted value.</summary>
public sealed class StudentDniRejectedException : Exception
{
    public StudentDniRejectedException(bool missing) : base(missing ? "The DNI is required." : "The DNI format is invalid.")
    {
        Missing = missing;
    }

    /// <summary>True when no DNI was submitted; false when it was submitted with an invalid format.</summary>
    public bool Missing { get; }
}
