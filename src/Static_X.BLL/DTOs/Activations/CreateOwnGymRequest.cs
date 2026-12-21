namespace BLL.DTOs.Activations;

/// <summary>Data an existing gym administrator supplies to create another gym of its own.</summary>
public sealed class CreateOwnGymRequest
{
    public string Key { get; init; }
    public string GymName { get; init; }

    public CreateOwnGymRequest(string key, string gymName)
    {
        Key = key;
        GymName = gymName;
    }
}
