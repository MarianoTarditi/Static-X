namespace BLL.DTOs.Activations;

/// <summary>Provisioned gym and whether its initial administrator was assigned directly instead of invited.</summary>
public sealed class ProvisionGymResponse
{
    public int GymId { get; }

    public bool AdministratorAssigned { get; }

    public ProvisionGymResponse(int gymId, bool administratorAssigned)
    {
        GymId = gymId;
        AdministratorAssigned = administratorAssigned;
    }
}
