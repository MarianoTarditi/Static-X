namespace DAL.Repositories.Exceptions;

/// <summary>Indicates that another live ficha of the same gym already holds the DNI lookup.</summary>
public sealed class DuplicateStudentDniException : Exception
{
    /// <summary>Represents the conflict without exposing the lookup value.</summary>
    public DuplicateStudentDniException() : base("The student DNI already exists in this gym.")
    {
    }
}
