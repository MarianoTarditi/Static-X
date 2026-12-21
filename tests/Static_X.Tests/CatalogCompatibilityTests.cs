using System.Text.Json;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class CatalogCompatibilityTests
{
    [Fact]
    public void Catalogs_KeepFormerEnumNamesAndValues()
    {
        Assert.Equal(new[] { "GymAdmin:1", "Trainer:2", "Student:3", "SuperAdmin:4" }, AccountRole.All.Select(r => $"{r}:{r.Value}"));
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 7 }, ReceptionReason.All.Select(r => r.Value));
        Assert.Equal(new[] { "Cash", "Transfer", "Card" }, PaymentMethod.All.Select(m => m.Name));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, LoginEmailChangeStatus.All.Select(s => s.Value));
        Assert.Same(AccountRole.Trainer, AccountRole.FromValue(2));
        Assert.Same(AccountRole.Trainer, AccountRole.FromName("Trainer"));
        Assert.Same(GymListSort.Name, (GymListSort)1);
        Assert.Equal(4, (int)AccountRole.SuperAdmin);
        Assert.Throws<ArgumentOutOfRangeException>(() => (AccountRole)99);
        Assert.False(AccountRole.TryFromName("trainer", out _));
    }

    [Theory]
    [InlineData("Expired", true)]
    [InlineData("expired", true)]
    [InlineData("3", true)]
    [InlineData("99", false)]
    [InlineData("", false)]
    public void TryParse_AcceptsNamesIgnoringCaseAndDefinedNumbers_LikeEnumBinding(string text, bool parsed)
    {
        Assert.Equal(parsed, PaymentStatus.TryParse(text, null, out var status));
        if (parsed) Assert.Same(PaymentStatus.Expired, status);
    }

    [Fact]
    public void Json_DefaultsToNumbers_AndAttributedPropertiesKeepNames()
    {
        Assert.Equal("1", JsonSerializer.Serialize(AccountRole.GymAdmin));
        Assert.Same(PaymentMethod.Transfer, JsonSerializer.Deserialize<PaymentMethod>("2"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PaymentMethod>("9"));
        Assert.Equal("{\"Trainer\":1}", JsonSerializer.Serialize(new Dictionary<AccountRole, int> { [AccountRole.Trainer] = 1 }));
        var json = JsonSerializer.Serialize(new { Role = AccountRole.Student, Reason = (ReceptionReason?)null });
        Assert.Equal("{\"Role\":3,\"Reason\":null}", json);
    }
}
