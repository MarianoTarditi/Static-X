using BLL.DTOs.Students;
using Entity;

namespace BLL;

/// <summary>Validates worksheet rows before previewing or importing student records.</summary>
public sealed partial class StudentService
{
    /// <summary>Normalizes eligible rows and returns an ordered outcome for every supplied row.</summary>
    public async Task<IReadOnlyList<StudentImportResult>> ImportAsync(int gymId, string actorId, Guid revision,
        IReadOnlyList<StudentImportRow> rows, bool confirm, CancellationToken ct)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || revision == Guid.Empty)
            throw new UnauthorizedAccessException();
        if (rows.Count is < 1 or > 200) throw new ArgumentException("Invalid import row count.", nameof(rows));

        var results = new StudentImportResult[rows.Count];
        var candidates = new Dictionary<string, (Student Student, int Index)>(StringComparer.Ordinal);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var first = row.FirstName?.Trim();
            var last = row.LastName?.Trim();
            var email = row.Email?.Trim();
            var status = "Ready";
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(last) || first.Length > 200 || last.Length > 200 ||
                first.Any(char.IsControl) || last.Any(char.IsControl)) status = "InvalidName";
            else
            {
                try { email = NormalizeEmail(email ?? string.Empty); }
                catch (ArgumentException) { status = "InvalidEmail"; }
                if (status == "Ready" && !candidates.TryAdd(email!, (new Student
                {
                    GymId = gymId, FirstName = first, LastName = last, Email = email!, IsActive = true
                }, i))) status = "DuplicateInFile";
            }
            results[i] = new StudentImportResult(row.Row, first, last, email, status);
        }

        var outcomes = await repository.ImportAsync(gymId, actorId, revision, candidates.Values.Select(value => value.Student).ToArray(), confirm, ct);
        foreach (var (email, candidate) in candidates)
        {
            var row = results[candidate.Index];
            if (outcomes.TryGetValue(email, out var id))
                results[candidate.Index] = new StudentImportResult(row.Row, row.FirstName, row.LastName, row.Email,
                    id.HasValue ? "Created" : "AlreadyExists", id);
        }
        return results;
    }
}
