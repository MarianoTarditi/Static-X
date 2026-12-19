namespace Entity;

/// <summary>Describes the outcome of an administrator-driven person name update.</summary>
public enum PersonNameUpdateStatus
{
    Updated,
    NotFound,
    SharedPerson
}
