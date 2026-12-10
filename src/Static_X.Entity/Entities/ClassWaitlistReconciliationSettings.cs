namespace Entity;

/// <summary>Contains the externally configured gym allowlist, empty by default and immutable for the host lifetime.</summary>
public sealed class ClassWaitlistReconciliationSettings
{
    public IReadOnlyList<int> GymIds { get; }

    public ClassWaitlistReconciliationSettings(IEnumerable<int> gymIds)
    {
        var ids = gymIds.Take(257).ToArray();
        if (ids.Length > 256 || ids.Any(id => id <= 0))
            throw new ArgumentException("Waitlist reconciliation requires at most 256 positive gym identifiers.", nameof(gymIds));
        GymIds = Array.AsReadOnly(ids.Distinct().Order().ToArray());
    }
}
