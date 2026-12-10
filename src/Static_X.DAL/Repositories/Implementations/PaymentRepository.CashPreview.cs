using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads cash preview aggregates from the selected gym's ledger.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Aggregates registrations by method and checks live authority in the same statement.</summary>
    public async Task<IReadOnlyList<PaymentCollection>> CashPreviewAsync(int gymId, string actorId, Guid membershipRevision,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        // SQLite stores registration instants as UTC text; compare the stored representation with UTC parameters.
        var registrations = context.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite"
            ? context.Payments.FromSqlInterpolated($"SELECT * FROM Payments WHERE GymId = {gymId} AND CreatedAt >= {fromUtc} AND CreatedAt < {toUtc}")
            : context.Payments.Where(payment => payment.GymId == gymId && payment.CreatedAt >= fromUtc && payment.CreatedAt < toUtc);

        var passes = context.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite"
            ? context.Set<ReceptionDayPass>().FromSqlInterpolated($"SELECT * FROM ReceptionDayPasses WHERE GymId = {gymId} AND CreatedAt >= {fromUtc} AND CreatedAt < {toUtc}")
            : context.Set<ReceptionDayPass>().Where(pass => pass.GymId == gymId && pass.CreatedAt >= fromUtc && pass.CreatedAt < toUtc);
        var sales = registrations.Select(payment => new { payment.GymId, payment.Method, payment.AmountCents, IsVoid = payment.VoidedAt != null })
            .Concat(passes.Select(pass => new { pass.GymId, pass.Method, pass.AmountCents, IsVoid = false }));
        var methods = sales.GroupBy(payment => new { payment.GymId, payment.Method })
            .Select(group => new
            {
                group.Key.GymId, group.Key.Method,
                ValidCount = group.Sum(payment => !payment.IsVoid ? 1 : 0),
                ValidCents = group.Sum(payment => !payment.IsVoid ? payment.AmountCents : 0L),
                VoidCount = group.Sum(payment => payment.IsVoid ? 1 : 0),
                VoidCents = group.Sum(payment => payment.IsVoid ? payment.AmountCents : 0L)
            });

        var rows = await (from gym in AuthorizedRecentGymQuery(gymId, actorId, membershipRevision)
                          join totals in methods on gym equals totals.GymId into aggregates
                          from totals in aggregates.DefaultIfEmpty()
                          select new { Method = (PaymentMethod?)totals.Method, ValidCount = (int?)totals.ValidCount,
                              ValidCents = (long?)totals.ValidCents, VoidCount = (int?)totals.VoidCount, VoidCents = (long?)totals.VoidCents })
            .ToArrayAsync(cancellationToken);
        if (rows.Length == 0) throw new UnauthorizedAccessException();
        return rows.Where(row => row.Method.HasValue).Select(row => new PaymentCollection
        {
            Method = row.Method.GetValueOrDefault(), ValidCount = row.ValidCount.GetValueOrDefault(),
            ValidCents = row.ValidCents.GetValueOrDefault(), VoidCount = row.VoidCount.GetValueOrDefault(),
            VoidCents = row.VoidCents.GetValueOrDefault()
        }).ToArray();
    }
}
