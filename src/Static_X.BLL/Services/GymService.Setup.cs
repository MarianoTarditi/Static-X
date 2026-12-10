using BLL.DTOs.Gyms;
using Entity;

namespace BLL;

/// <summary>Validates and maps resumable gym setup progress.</summary>
public sealed partial class GymService
{
    /// <summary>Returns the last saved step or the initial profile step.</summary>
    public async Task<GymSetupResponse> ReadSetupAsync(int gymId, string actorId, Guid revision, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        return MapSetup(await repository.ReadSetupProgressAsync(gymId, actorId, revision, ct));
    }

    /// <summary>Saves an allowed step independently of operational settings and billing.</summary>
    public async Task<GymSetupResponse> SaveSetupAsync(int gymId, string actorId, Guid revision, GymSetupRequest request, CancellationToken ct)
    {
        ValidateProfileScope(gymId, actorId, revision);
        if (request?.Step is not ("Profile" or "Plans" or "Payments" or "Review" or "Completed"))
            throw new ArgumentException("Unknown gym setup step.", nameof(request));
        return MapSetup(await repository.SaveSetupProgressAsync(gymId, actorId, revision, request.Step, clock.GetUtcNow(), ct));
    }

    /// <summary>Maps the saved cursor or creates the initial response without writing state.</summary>
    private static GymSetupResponse MapSetup(GymSetupProgress? progress) => new(progress?.Step ?? "Profile", progress?.UpdatedAt);
}
