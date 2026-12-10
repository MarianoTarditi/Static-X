using BLL.DTOs.Payments;
using Entity;

namespace BLL;

/// <summary>Validates cash closing and projects the persisted ledger snapshot.</summary>
public sealed partial class PaymentService
{
    /// <summary>Validates scope and pagination before returning stored closing snapshots.</summary>
    public async Task<CashClosingPageResponse> CashClosingHistoryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CashClosingHistoryRequest request, CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, role, actorId, membershipRevision);
        ArgumentNullException.ThrowIfNull(request);
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || offset > int.MaxValue)
            throw new ArgumentException("Invalid cash closing history pagination.", nameof(request));

        var (items, totalCount) = await repository.CashClosingHistoryAsync(gymId, actorId, membershipRevision,
            (int)offset, request.PageSize, cancellationToken);
        return new CashClosingPageResponse(items.Select(MapCashClosing).ToArray(), request.Page, request.PageSize, totalCount);
    }

    /// <summary>Confirms counted cash and snapshots the day using totals read under the tenant lock.</summary>
    public async Task<CashClosingResponse> CloseCashAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CashClosingRequest request, CancellationToken cancellationToken)
    {
        ValidateCashClosingScope(gymId, role, actorId, membershipRevision);

        ArgumentNullException.ThrowIfNull(request);
        var explanation = string.IsNullOrWhiteSpace(request.Explanation) ? null : request.Explanation.Trim();
        if (request.RequestKey == Guid.Empty || request.BusinessDate == default || request.BusinessDate == DateOnly.MaxValue ||
            request.ExpectedCashCents is not (>= 0) || request.CountedCashCents is not (>= 0) || request.Explanation?.Length > 500 ||
            (request.CountedCashCents != request.ExpectedCashCents && explanation is null))
            throw new ArgumentException("Invalid cash closing request.", nameof(request));

        var requested = new CashClosing
        {
            GymId = gymId, BusinessDate = request.BusinessDate, RequestKey = request.RequestKey, ClosedBy = actorId,
            ExpectedCashCents = request.ExpectedCashCents.Value, CountedCashCents = request.CountedCashCents.Value,
            Explanation = explanation
        };
        var saved = await repository.CloseCashAsync(requested, membershipRevision,
            PaymentCoveragePolicy.BusinessDayStartUtc(requested.BusinessDate),
            PaymentCoveragePolicy.BusinessDayStartUtc(requested.BusinessDate.AddDays(1)), rows =>
            {
                var now = time.GetUtcNow();
                var byMethod = rows.ToDictionary(row => row.Method);
                if (PaymentCoveragePolicy.BusinessDate(now) != requested.BusinessDate ||
                    (byMethod.GetValueOrDefault(PaymentMethod.Cash)?.ValidCents ?? 0) != requested.ExpectedCashCents)
                    throw new InvalidOperationException("The cash preview is stale.");

                requested.ClosedAt = now;
                foreach (var method in Enum.GetValues<PaymentMethod>())
                {
                    var row = byMethod.GetValueOrDefault(method);
                    requested.Methods.Add(new CashClosingMethod
                    {
                        Method = method, ValidCount = row?.ValidCount ?? 0, ValidCents = row?.ValidCents ?? 0,
                        VoidCount = row?.VoidCount ?? 0, VoidCents = row?.VoidCents ?? 0
                    });
                }
            }, cancellationToken);

        return MapCashClosing(saved);
    }

    /// <summary>Requires trusted selected administrator scope for cash closing operations.</summary>
    private static void ValidateCashClosingScope(int gymId, AccountRole role, string actorId, Guid membershipRevision)
    {
        if (gymId <= 0 || role != AccountRole.GymAdmin || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 ||
            membershipRevision == Guid.Empty) throw new UnauthorizedAccessException();
    }

    /// <summary>Maps the stored snapshot without recalculating its totals from the ledger.</summary>
    private static CashClosingResponse MapCashClosing(CashClosing saved) =>
        new CashClosingResponse(saved.BusinessDate, saved.ClosedBy, saved.ClosedAt, saved.ExpectedCashCents,
            saved.CountedCashCents, saved.Explanation, saved.Methods.OrderBy(row => row.Method)
                .Select(row => new PaymentCollectionMethodResponse(row.Method, row.ValidCount, row.ValidCents, row.VoidCount, row.VoidCents)).ToArray());
}
