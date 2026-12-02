namespace DAL.Repositories.Exceptions;

/// <summary>Indicates that the student email already exists within the same gym.</summary>
public sealed class DuplicateStudentEmailException : Exception
{
    /// <summary>Represents the integrity conflict without exposing provider details.</summary>
    public DuplicateStudentEmailException() : base("The student email already exists in this gym.")
    {
    }
}
