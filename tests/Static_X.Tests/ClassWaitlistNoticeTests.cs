using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using System.Reflection;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassWaitlistNoticeTests
{
    [Fact]
    public void NoticeStorage_IsPresentAndContainsNoRecipientData()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var notice = Assert.Single(db.Model.GetEntityTypes(), t => t.GetTableName() == "ClassWaitlistNotices");
        // Exhaustive storage contract: reject any added field, including contacts disguised under an unrelated name.
        // DispatchPhoneNumberId is Meta's business sending resource identifier, never the Student's phone number.
        var allowed = new (string Name, Type ClrType, bool IsNullable, int? MaxLength)[]
        {
            ("GymId", typeof(int), false, null),
            ("OfferId", typeof(Guid), false, null),
            ("CreatedAt", typeof(DateTimeOffset), false, null),
            ("NextAttemptAt", typeof(DateTimeOffset), false, null),
            ("Attempts", typeof(int), false, null),
            ("State", typeof(ClassWaitlistNoticeState), false, null),
            ("LeaseId", typeof(Guid?), true, null),
            ("LeaseExpiresAt", typeof(DateTimeOffset?), true, null),
            ("CompletedAt", typeof(DateTimeOffset?), true, null),
            ("DispatchStartedAt", typeof(DateTimeOffset?), true, null),
            ("ProviderMessageId", typeof(string), true, 512),
            ("DispatchWabaId", typeof(string), true, 32),
            ("DispatchPhoneNumberId", typeof(string), true, 32),
            ("StatusMessageId", typeof(string), true, 512),
            ("DeliveryEvidence", typeof(ClassWaitlistDispatchEvidence), false, null),
            ("StatusConflict", typeof(bool), false, null)
        };
        Assert.Equal(allowed.OrderBy(property => property.Name, StringComparer.Ordinal), notice.GetProperties()
            .Select(property => (property.Name, property.ClrType, property.IsNullable, MaxLength: property.GetMaxLength()))
            .OrderBy(property => property.Name, StringComparer.Ordinal));
        Assert.Equal(new[] { "GymId", "OfferId" }, notice.FindPrimaryKey()!.Properties.Select(p => p.Name));
    }

    [Fact]
    public void NoticePolling_TranslatesBoundedOrderedTenantQueryOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var repository = new ClassScheduleRepository(db, TimeProvider.System);
        var query = (IQueryable<ClassWaitlistNotice>)typeof(ClassScheduleRepository)
            .GetMethod("DueNotices", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(repository, [1, new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero)])!;
        var sql = query.ToQueryString();
        Assert.Contains("TOP(", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("[GymId] =", sql);
        Assert.Contains("[NextAttemptAt] <=", sql);
        Assert.Contains("[LeaseExpiresAt] <=", sql);
        Assert.DoesNotContain("OFFSET", sql);
    }
}
