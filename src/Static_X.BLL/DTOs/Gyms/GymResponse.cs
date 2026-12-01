namespace BLL.DTOs.Gyms;

/// <summary>Gym identity, name and persisted operational access flag.</summary>
public sealed class GymResponse
{
    public int Id { get; }
    public string Nombre { get; }
    public bool IsEnabled { get; }

    public GymResponse(int id, string nombre, bool isEnabled = false)
    {
        Id = id;
        Nombre = nombre;
        IsEnabled = isEnabled;
    }
}
