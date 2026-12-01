using Entity;

namespace DAL.Repositories.Models;

public sealed class GymSubscriptionCommit
{
    public IReadOnlyList<GymSubscriptionEntry> Entries { get; }
    public bool RevokeMemberships { get; }
    public GymSubscriptionEntry Result { get; }

    public GymSubscriptionCommit(IReadOnlyList<GymSubscriptionEntry> entries, bool revokeMemberships,
        GymSubscriptionEntry result)
    {
        Entries = entries;
        RevokeMemberships = revokeMemberships;
        Result = result;
    }
}
