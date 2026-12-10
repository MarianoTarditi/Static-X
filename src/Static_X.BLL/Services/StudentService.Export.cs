using BLL.DTOs.Students;

namespace BLL;

/// <summary>Validates explicit roster selections before exporting student data.</summary>
public sealed partial class StudentService
{
    /// <summary>Returns the complete authorized selection, or null if any selected ficha is unavailable.</summary>
    public async Task<IReadOnlyList<StudentResponse>?> ExportSelectedAsync(int gymId, string actorId, Guid revision, ExportStudentsRequest request, CancellationToken ct)
    {
        if (gymId <= 0 || revision == Guid.Empty || !IsAssignmentIdentifier(actorId)) throw new UnauthorizedAccessException();
        if (request?.StudentIds is not { Length: >= 1 and <= 200 } ids || ids.Any(id => id <= 0))
            throw new ArgumentException("Select between 1 and 200 valid student identifiers.", nameof(request));

        var distinct = ids.Distinct().ToArray();
        var selected = await repository.ReadSelectedForExportAsync(gymId, actorId, revision, distinct, ct);
        return selected.Count == distinct.Length ? mapper.Map<StudentResponse[]>(selected) : null;
    }
}
