using BLL.DTOs.Reception;
using Entity;

namespace BLL;

/// <summary>Validates day pass prices, sales and printable receipts.</summary>
public sealed partial class ReceptionService
{
    /// <summary>Reports that day pass sales are disabled for the selected gym.</summary>
    public async Task<DayPassPriceSettings> GetDayPassPriceAsync(int gymId, AccountRole role, string actorId, Guid revision, CancellationToken ct)
    {
        ValidateStaff(gymId, role, actorId, revision);
        return new DayPassPriceSettings { AmountCents = await repository.GetDayPassPriceAsync(gymId, role, actorId, revision, ct) };
    }

    /// <summary>Validates a gym administrator's replacement price in whole cents.</summary>
    public async Task<DayPassPriceSettings> SetDayPassPriceAsync(int gymId, AccountRole role, string actorId, Guid revision, DayPassPriceSettings request, CancellationToken ct)
    {
        ValidateStaff(gymId, role, actorId, revision);
        if (role != AccountRole.GymAdmin) throw new UnauthorizedAccessException();
        var settings = await GetDayPassPriceAsync(gymId, role, actorId, revision, ct);
        if (request is null || request.AmountCents < 0) throw new ArgumentException("Invalid day pass price.");
        if (request.AmountCents != 0) throw new DayPassSaleConflictException("Day pass sales are disabled.");
        return settings;
    }

    /// <summary>Rejects new day pass sales after validating the selected staff member.</summary>
    public async Task<DayPassReceiptResponse?> SellDayPassAsync(int gymId, AccountRole role, string actorId, Guid revision, int studentId, SellDayPassRequest request, CancellationToken ct)
    {
        ValidateStaff(gymId, role, actorId, revision);
        await GetDayPassPriceAsync(gymId, role, actorId, revision, ct);
        throw new DayPassSaleConflictException("Day pass sales are disabled.");
    }

    /// <summary>Returns the original authorized sale with its expiry.</summary>
    public async Task<DayPassReceiptResponse?> ReadDayPassAsync(int gymId, AccountRole role, string actorId, Guid revision, long id, CancellationToken ct)
    {
        ValidateStaff(gymId, role, actorId, revision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var row = await repository.ReadDayPassAsync(gymId, role, actorId, revision, id, ct);
        return row is null ? null : ToDayPassReceipt(row);
    }

    /// <summary>Maps a receipt with expiry at the next local midnight.</summary>
    private static DayPassReceiptResponse ToDayPassReceipt(ReceptionDayPass row) => new(row.Id, row.StudentId, row.BusinessDate,
        PaymentCoveragePolicy.BusinessDayStartUtc(row.BusinessDate.AddDays(1)), row.AmountCents, row.Method, row.CreatedAt);
}
