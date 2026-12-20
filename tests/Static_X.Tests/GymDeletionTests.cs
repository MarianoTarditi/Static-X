using BLL.DTOs.Gyms;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed class GymDeletionTests
{
    [Fact]
    public async Task Delete_OperationalGym_RefusesAndKeepsItListed()
    {
        await using var f = await GymSubscriptionServiceTests.Fixture.CreateAsync();
        await f.Start();
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Service.DeleteAsync(1, "platform", true));
        Assert.Null((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).DeletedAt);
        Assert.Equal(2, (await f.Service.ListAsync(new GymDirectoryRequest())).TotalCount);
    }

    [Fact]
    public async Task Delete_SuspendedGym_HidesItAndRefusesFurtherOperations()
    {
        await using var f = await GymSubscriptionServiceTests.Fixture.CreateAsync();
        await f.Start();
        await f.Apply("Suspend");
        Assert.True(await f.Service.DeleteAsync(1, "platform", true));
        f.Db.ChangeTracker.Clear();
        Assert.NotNull((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).DeletedAt);
        var list = await f.Service.ListAsync(new GymDirectoryRequest());
        Assert.Equal(1, list.TotalCount);
        Assert.DoesNotContain(list.Items, g => g.Id == 1);
        Assert.Null(await f.Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest()));
        Assert.Null(await f.Service.ListAdministratorsAsync(1, "platform", true, new GymListRequest()));
        Assert.Null(await f.Apply("Resume"));
        Assert.False((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).IsEnabled);
        Assert.False(await f.Service.DeleteAsync(1, "platform", true));
    }

    [Fact]
    public async Task Delete_WithoutPlatformAuthority_IsRefused()
    {
        await using var f = await GymSubscriptionServiceTests.Fixture.CreateAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.DeleteAsync(1, "admin", false));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.DeleteAsync(1, "admin", true));
    }
}
