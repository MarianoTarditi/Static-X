namespace Entity;

/// <summary>Contains the roster page and the count for the same filters.</summary>
public sealed class StudentRosterPage
{
    public StudentRosterPage(IReadOnlyList<StudentRosterRow> items, int totalCount)
    {
        Items = items;
        TotalCount = totalCount;
    }

    public IReadOnlyList<StudentRosterRow> Items { get; }
    public int TotalCount { get; }
}
