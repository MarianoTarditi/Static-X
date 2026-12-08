using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Coordinates bounded manually constructed dispatch with irreversible pre-attempt persistence.</summary>
public sealed class ClassWaitlistDispatchProcessor : IClassWaitlistDispatchProcessor
{
    private readonly IClassScheduleRepository repository;
    private readonly IClassWaitlistDispatchRecipientResolver resolver;
    private readonly IClassWaitlistDispatchTransport transport;

    /// <summary>Receives scoped persistence and explicitly supplied resolver and transport without runtime activation.</summary>
    public ClassWaitlistDispatchProcessor(IClassScheduleRepository repository,
        IClassWaitlistDispatchRecipientResolver resolver, IClassWaitlistDispatchTransport transport)
    {
        this.repository = repository;
        this.resolver = resolver;
        this.transport = transport;
    }

    /// <summary>Commits each exact authorization boundary before transport and never reclaims a possibly invoked attempt.</summary>
    public async Task<int> ProcessAsync(int gymId, int limit, CancellationToken cancellationToken)
    {
        if (gymId <= 0) throw new ArgumentOutOfRangeException(nameof(gymId));
        if (limit is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(limit));
        var processed = 0;
        for (var i = 0; i < limit; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var binding = await repository.ReadWaitlistDispatchAsync(gymId, cancellationToken);
            if (binding is null) break;
            var recipient = await resolver.ResolveAsync(binding.GymId, binding.OfferId, binding.SenderDigest, cancellationToken);
            var matches = WaitlistWhatsAppService.IsCanonicalPhone(recipient ?? string.Empty) &&
                WaitlistWhatsAppService.Digest("sender:" + recipient) == binding.SenderDigest;
            var correlated = transport as IClassWaitlistDispatchCorrelatedTransport;
            var identity = correlated?.SendingIdentity;
            var attemptId = await repository.BeginWaitlistDispatchAsync(binding, matches, cancellationToken,
                identity is null ? null : new ClassWaitlistDispatchIdentity(identity.WabaId, identity.PhoneNumberId));
            processed++;
            if (attemptId is null) continue;

            ClassWaitlistDispatchResult observation;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var result = await (correlated is null ? transport.DispatchAsync(recipient!, timeout.Token) :
                    correlated.DispatchAsync(recipient!, attemptId.Value, timeout.Token)).WaitAsync(timeout.Token);
                observation = new ClassWaitlistDispatchResult(result.Outcome, result.MessageId);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The committed marker remains uncertain, even if cancellation prevented the actual invocation.
                throw;
            }
            catch (Exception)
            {
                // Never persist exception details, recipients or credentials, and never infer rejection from an exception.
                observation = new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Ambiguous);
            }
            await repository.CompleteWaitlistDispatchAsync(gymId, binding.OfferId, attemptId.Value, observation, cancellationToken);
        }
        return processed;
    }
}
