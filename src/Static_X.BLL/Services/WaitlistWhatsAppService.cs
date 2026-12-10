using System.Security.Cryptography;
using System.Text;
using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;

namespace BLL;

/// <summary>Coordinates explicit own authorization and digest-only single-use sender verification without a provider.</summary>
public sealed class WaitlistWhatsAppService : IWaitlistWhatsAppService
{
    private readonly IWaitlistWhatsAppRepository repository;
    private readonly TimeProvider clock;

    /// <summary>Receives entity-based persistence and the authorization clock.</summary>
    public WaitlistWhatsAppService(IWaitlistWhatsAppRepository repository, TimeProvider clock)
    {
        this.repository = repository;
        this.clock = clock;
    }

    /// <summary>Reports effective verified or unexpired pending state without revealing sender or stored digests.</summary>
    public async Task<WaitlistWhatsAppStatusResponse> ReadAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        ValidateScope(gymId, actorId, revision);
        var consent = await repository.ReadAsync(gymId, actorId, revision, cancellationToken);
        return new WaitlistWhatsAppStatusResponse(consent?.VerifiedAt is not null,
            consent?.ChallengeDigest is not null && consent.ExpiresAt > clock.GetUtcNow());
    }

    /// <summary>Issues a 256-bit ten-minute code only after explicit authorization and strict canonical sender validation.</summary>
    public async Task<WaitlistWhatsAppChallengeResponse> StartAsync(int gymId, string actorId, Guid revision,
        WaitlistWhatsAppStartRequest request, CancellationToken cancellationToken)
    {
        ValidateScope(gymId, actorId, revision);
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Authorize || !IsCanonicalPhone(request.Phone)) throw new ArgumentException("Invalid consent request.", nameof(request));
        var challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var consent = await repository.StartAsync(gymId, actorId, revision, Digest("sender:" + request.Phone),
            Digest("challenge:" + challenge), TimeSpan.FromMinutes(10), cancellationToken);
        return new WaitlistWhatsAppChallengeResponse(challenge, consent.ExpiresAt!.Value);
    }

    /// <summary>Revokes pending and verified consent for the selected Student without a payment prerequisite.</summary>
    public Task RevokeAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        ValidateScope(gymId, actorId, revision);
        return repository.RevokeAsync(gymId, actorId, revision, cancellationToken);
    }

    /// <summary>Accepts only explicit canonical international numbers, without guessing a country or adopting ficha data.</summary>
    internal static bool IsCanonicalPhone(string? phone) => phone is { Length: >= 3 and <= 16 } && phone[0] == '+' &&
        phone[1] is >= '1' and <= '9' && phone.Skip(2).All(c => c is >= '0' and <= '9');

    /// <summary>Hashes domain-separated evidence without retaining raw phone numbers or challenges.</summary>
    internal static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>Rejects malformed trusted context before any persistence operation.</summary>
    private static void ValidateScope(int gymId, string actorId, Guid revision)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || revision == Guid.Empty)
            throw new UnauthorizedAccessException();
    }
}
