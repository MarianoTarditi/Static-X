using BLL;
using BLL.DTOs.Gyms;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed class GymSubscriptionConcurrencyTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConcurrentPayments_SameKeyReplays_DistinctKeysCannotOverpay(bool sameKey)
    {
        var connection = $"Data Source=subscription-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Default Timeout=10";
        await using var fixture = await GymSubscriptionServiceTests.Fixture.CreateAsync(connectionString: connection);
        await fixture.Start();
        var key = Guid.NewGuid();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 2).Select(index => Task.Run(async () =>
        {
            await using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options);
            var service = new GymService(new GymRepository(db), TestMapper.Instance, fixture.Clock);
            await start.Task;
            try
            {
                return (Result: await service.ExecuteSubscriptionAsync(1, "platform", true, new GymSubscriptionRequest
                {
                    Action = "Payment",
                    AmountCents = 7000,
                    ReceivedAt = fixture.Clock.Now,
                    Key = sameKey || index == 0 ? key : Guid.NewGuid()
                }), Conflict: false);
            }
            catch (InvalidOperationException exception) when (exception.Message == "Payment exceeds outstanding debt.")
            {
                return (Result: (GymSubscriptionEntryResponse?)null, Conflict: true);
            }
        })).ToArray();
        start.SetResult();
        var results = await Task.WhenAll(attempts);
        if (sameKey)
        {
            Assert.All(results, result => Assert.False(result.Conflict));
            Assert.Equal(results[0].Result!.Id, results[1].Result!.Id);
        }
        else
        {
            Assert.Single(results, result => result.Conflict);
            Assert.Single(results, result => result.Result is not null);
        }
        Assert.Single(await fixture.Db.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Payment").ToArrayAsync());
        Assert.Equal(3000, (await fixture.Read()).DebtCents);
        Assert.Single(await fixture.Db.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Charge").ToArrayAsync());
    }
}
