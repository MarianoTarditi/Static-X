using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task NotificationInbox_ReadStateIsIndependentForOtherAdminsAndGyms()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var scope = Scope(app, out var db);
        var owner = await db.GymMemberships.SingleAsync(row => row.AccountId == "GymAdmin" && row.GymId == 1);
        var peer = await db.GymMemberships.SingleAsync(row => row.AccountId == "Trainer" && row.GymId == 1);
        peer.Role = AccountRole.GymAdmin;
        var otherGym = new GymMembership { AccountId = owner.AccountId, GymId = 2, Role = AccountRole.GymAdmin,
            IsEnabled = true, IsAccepted = true };
        db.GymMemberships.Add(otherGym);
        await db.SaveChangesAsync();

        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var selection = await app.PostAsync(admin, "/api/account/memberships/select", new { gymId = 1 });
        selection.EnsureSuccessStatusCode();
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 15, 0, 0, TimeSpan.Zero);
        using var close = await app.PostAsync(admin, "/api/payments/cash/close", new
        {
            requestKey = Guid.NewGuid(), businessDate = "2026-11-16", expectedCashCents = 0, countedCashCents = 99,
            explanation = "Test discrepancy"
        });
        close.EnsureSuccessStatusCode();

        var repository = new NotificationRepository(db);
        var ownerInbox = await repository.ReadAsync(1, owner.AccountId, owner.Revision, false, null, 20, default);
        var id = Assert.Single(ownerInbox.Items).Id;
        Assert.Equal(1, ownerInbox.UnreadCount);
        Assert.False(await repository.MarkReadAsync(1, peer.AccountId, peer.Revision, id, app.Clock.Now, default));
        Assert.False(await repository.MarkReadAsync(2, otherGym.AccountId, otherGym.Revision, id, app.Clock.Now, default));
        Assert.Empty((await repository.ReadAsync(2, otherGym.AccountId, otherGym.Revision, false, null, 20, default)).Items);
        Assert.True(await repository.MarkReadAsync(1, owner.AccountId, owner.Revision, null, app.Clock.Now, default));
        Assert.Equal(0, (await repository.ReadAsync(1, owner.AccountId, owner.Revision, false, null, 20, default)).UnreadCount);
        var peerInbox = await repository.ReadAsync(1, peer.AccountId, peer.Revision, true, null, 20, default);
        Assert.Equal(1, peerInbox.UnreadCount);
        Assert.NotEqual(id, Assert.Single(peerInbox.Items).Id);
    }
}
