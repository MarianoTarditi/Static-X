using BLL.DTOs.Gyms;
using Entity;

namespace BLL;

/// <summary>Validates public trial inquiries and coordinates private platform listing.</summary>
public sealed partial class GymService
{
    /// <summary>Normalizes the contact number and stores the inquiry without provisioning a gym.</summary>
    public Task SubmitTrialRequestAsync(SubmitGymTrialRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.GymName?.Trim();
        var phone = request.WhatsApp?.Trim();
        if (request.Key == Guid.Empty || name is null || name.Length is < 1 or > 200 || name.Any(char.IsControl) ||
            phone is null || phone.Length is < 2 or > 40 || phone[0] != '+' ||
            phone.Skip(1).Any(character => !char.IsAsciiDigit(character) && character is not (' ' or '-' or '(' or ')')))
            throw new ArgumentException("Invalid trial request.", nameof(request));
        var digits = string.Concat(phone.Where(char.IsAsciiDigit));
        if (digits.Length is < 8 or > 15 || digits[0] == '0') throw new ArgumentException("Invalid international number.", nameof(request));
        return repository.AddTrialRequestAsync(new GymTrialRequest
        {
            Id = request.Key, GymName = name, WhatsApp = "+" + digits, CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        }, cancellationToken);
    }

    /// <summary>Validates the platform operator and returns the requested page of inquiries.</summary>
    public async Task<GymTrialRequestPageResponse> ListTrialRequestsAsync(string actorId, bool isPlatformAdministrator,
        GymListRequest request, CancellationToken cancellationToken)
    {
        if (!isPlatformAdministrator || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || actorId.Any(char.IsControl))
            throw new UnauthorizedAccessException();
        var offset = ValidatePage(request);
        var (items, total) = await repository.ListTrialRequestsAsync(actorId, offset, request.PageSize, cancellationToken);
        return new GymTrialRequestPageResponse(mapper.Map<GymTrialRequestResponse[]>(items), request.Page, request.PageSize, total);
    }
}
