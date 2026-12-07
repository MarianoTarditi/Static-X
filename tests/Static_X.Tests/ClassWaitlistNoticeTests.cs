using DAL;
using DAL.Repositories.Implementation;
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
        Assert.DoesNotContain(notice.GetProperties(), p => p.Name.Contains("Email") || p.Name.Contains("Phone") || p.Name.Contains("Recipient"));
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
