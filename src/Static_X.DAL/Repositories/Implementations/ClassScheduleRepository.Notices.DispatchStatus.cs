using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Accumulates exact-attempt provider evidence without reclaiming dispatch or altering HTTP observations.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Serializes callback evidence with completion under the tenant mutex and rejects unfenced historical attempts.</summary>
    public async Task<bool> RecordWaitlistDispatchStatusAsync(int gymId, Guid attemptId, ClassWaitlistDispatchIdentity sendingIdentity,
        string messageId, ClassWaitlistDispatchEvidence evidence, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || attemptId == Guid.Empty || messageId is not { Length: > 0 and <= 512 } ||
            messageId.Any(c => c < '!' || c > '~') || evidence == ClassWaitlistDispatchEvidence.None || ((int)evidence & ~15) != 0)
            return false;
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        var notice = await context.ClassWaitlistNotices.SingleOrDefaultAsync(n => n.GymId == gymId && n.LeaseId == attemptId,
            cancellationToken);
        if (notice is null) return false;
        await context.Entry(notice).ReloadAsync(cancellationToken);
        if (notice.LeaseId != attemptId || notice.DispatchStartedAt is null ||
            notice.State is not (ClassWaitlistNoticeState.DispatchStarted or ClassWaitlistNoticeState.ProviderAccepted or
                ClassWaitlistNoticeState.ProviderRejected or ClassWaitlistNoticeState.DispatchAmbiguous) ||
            !string.Equals(notice.DispatchWabaId, sendingIdentity.WabaId, StringComparison.Ordinal) ||
            !string.Equals(notice.DispatchPhoneNumberId, sendingIdentity.PhoneNumberId, StringComparison.Ordinal)) return false;

        var conflicting = notice.StatusMessageId is not null && !string.Equals(notice.StatusMessageId, messageId, StringComparison.Ordinal) ||
            notice.ProviderMessageId is not null && !string.Equals(notice.ProviderMessageId, messageId, StringComparison.Ordinal) ||
            await context.ClassWaitlistNotices.AnyAsync(n => n.LeaseId != attemptId &&
                n.DispatchWabaId == sendingIdentity.WabaId && n.DispatchPhoneNumberId == sendingIdentity.PhoneNumberId &&
                (n.ProviderMessageId == messageId || n.StatusMessageId == messageId), cancellationToken);
        if (conflicting) notice.StatusConflict = true;
        else
        {
            notice.StatusMessageId = messageId;
            notice.DeliveryEvidence |= evidence;
            if (notice.State == ClassWaitlistNoticeState.ProviderRejected) notice.StatusConflict = true;
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return !conflicting;
    }
}
