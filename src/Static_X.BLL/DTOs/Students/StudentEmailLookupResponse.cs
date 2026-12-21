using System.Text.Json.Serialization;
using Entity;

namespace BLL.DTOs.Students;

/// <summary>Minimal ficha data returned by the exact email lookup used to avoid duplicate fichas.</summary>
public sealed class StudentEmailLookupResponse
{
    public StudentEmailLookupResponse(int id, string firstName, string lastName, bool isActive, StudentRosterAppAccessState appAccessState)
    {
        Id = id;
        FirstName = firstName;
        LastName = lastName;
        IsActive = isActive;
        AppAccessState = appAccessState;
    }

    public int Id { get; }

    public string FirstName { get; }

    public string LastName { get; }

    public bool IsActive { get; }

    [JsonConverter(typeof(SmartEnumNameJsonConverter<StudentRosterAppAccessState>))]
    public StudentRosterAppAccessState AppAccessState { get; }
}
