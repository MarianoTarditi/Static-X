using System.Data.Common;
using System.Text.Json;
using DAL;
using DAL.Repositories.Implementation;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task TrainerRepository_ListingProjectsOnlySafeColumnsWithDatabaseCountOrderingAndBoundsWithoutTrackingOrWrites()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var commands = new TrainerCommands();
        await using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).AddInterceptors(commands).Options);
        await db.Database.EnsureCreatedAsync();
        db.Gimnasios.AddRange(new Gym { Id = 1, Name = "First" }, new Gym { Id = 2, Name = "Second" });
        db.Users.AddRange(
            new IdentityAccount { Id = "z", UserName = "z", GymId = 1, Role = AccountRole.Trainer, Email = "z@example.invalid", IsEnabled = false },
            new IdentityAccount { Id = "a", UserName = "a", GymId = 1, Role = AccountRole.Trainer, Email = "a@example.invalid", EmailConfirmed = true },
            new IdentityAccount { Id = "foreign", UserName = "foreign", GymId = 2, Role = AccountRole.Trainer, Email = "foreign@example.invalid" },
            new IdentityAccount { Id = "student", UserName = "student", GymId = 1, Role = AccountRole.Student, Email = "student@example.invalid" });
        foreach (var entry in db.ChangeTracker.Entries<IdentityAccount>())
            entry.Entity.NormalizedEmail = entry.Entity.Email!.ToUpperInvariant();
        db.GymMemberships.AddRange(
            new GymMembership { AccountId = "z", GymId = 1, Role = AccountRole.Trainer, IsBlocked = true },
            new GymMembership { AccountId = "a", GymId = 1, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true },
            new GymMembership { AccountId = "foreign", GymId = 2, Role = AccountRole.Trainer },
            new GymMembership { AccountId = "student", GymId = 1, Role = AccountRole.Student });
        await db.SaveChangesAsync();
        db.Alumnos.AddRange(new Student { Id = 101, GymId = 1, Email = "one@example.invalid" }, new Student { Id = 102, GymId = 1, Email = "two@example.invalid" }, new Student { Id = 103, GymId = 2, Email = "three@example.invalid" });
        await db.SaveChangesAsync();
        db.Set<StudentTrainerAssignment>().AddRange(
            new StudentTrainerAssignment { GymId = 1, StudentId = 101, TrainerAccountId = "z" },
            new StudentTrainerAssignment { GymId = 1, StudentId = 102, TrainerAccountId = "a" },
            new StudentTrainerAssignment { GymId = 2, StudentId = 103, TrainerAccountId = "foreign" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        commands.Commands.Clear();
        var repository = new AccountRepository(db, null!, null!, new EphemeralDataProtectionProvider());
        using var cancellation = new CancellationTokenSource();
        var page = await repository.ListTrainersAsync(1, 1, 1, cancellation.Token);
        Assert.Equal(2, page.TotalCount);
        var item = Assert.Single(page.Items);
        Assert.Equal(("z", "z@example.invalid", false, false), (item.AccountId, item.Email, item.IsEnabled, item.EmailConfirmed));
        Assert.Equal(1, item.AssignedStudentCount);
        Assert.True(item.IsBlocked);
        Assert.False(item.IsAccepted);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(2, commands.Commands.Count);
        Assert.Contains("COUNT(*)", commands.Commands[0]);
        var sql = commands.Commands[1];
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("LIMIT", sql);
        Assert.Contains("OFFSET", sql);
        Assert.All(commands.Commands, command =>
        {
            Assert.StartsWith("SELECT", command);
            Assert.Contains("\"GymId\"", command);
            Assert.Contains("\"Role\"", command);
            Assert.DoesNotContain("PasswordHash", command);
            Assert.DoesNotContain("SecurityStamp", command);
            Assert.DoesNotContain("ConcurrencyStamp", command);
        });
        Assert.Equal(cancellation.Token, commands.LastToken);
        Assert.Null(db.Model.FindEntityType(typeof(TrainerAccountProjection)));
    }

    [Fact]
    public async Task TrainerRepository_RegistrationDateIsLatestConsumedSameGymTrainerInvitationOnly()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.Gimnasios.AddRange(new Gym { Id = 1, Name = "First" }, new Gym { Id = 2, Name = "Second" });
        db.Users.AddRange(
            new IdentityAccount { Id = "joined", UserName = "joined", Email = "joined@example.invalid", NormalizedEmail = "JOINED@EXAMPLE.INVALID" },
            new IdentityAccount { Id = "pending", UserName = "pending", Email = "pending@example.invalid", NormalizedEmail = "PENDING@EXAMPLE.INVALID" });
        db.GymMemberships.AddRange(
            new GymMembership { AccountId = "joined", GymId = 1, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true },
            new GymMembership { AccountId = "joined", GymId = 2, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true },
            new GymMembership { AccountId = "pending", GymId = 1, Role = AccountRole.Trainer });
        var joinedAt = new DateTime(2026, 10, 5, 13, 0, 0, DateTimeKind.Utc);
        db.ActivationInvitations.AddRange(
            new ActivationInvitation { Id = Guid.NewGuid(), GymId = 1, AccountId = "joined", ExpectedRole = AccountRole.Trainer, TokenHash = "h1", ExpiresAt = joinedAt.AddDays(1), ConsumedAt = joinedAt },
            new ActivationInvitation { Id = Guid.NewGuid(), GymId = 2, AccountId = "joined", ExpectedRole = AccountRole.Trainer, TokenHash = "h2", ExpiresAt = joinedAt.AddDays(30), ConsumedAt = joinedAt.AddDays(20) },
            new ActivationInvitation { Id = Guid.NewGuid(), GymId = 1, AccountId = "pending", ExpectedRole = AccountRole.Trainer, TokenHash = "h3", ExpiresAt = joinedAt.AddDays(1) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var repository = new AccountRepository(db, null!, null!, new EphemeralDataProtectionProvider());

        var page = await repository.ListTrainersAsync(1, 0, 20, default);

        Assert.Equal(joinedAt, page.Items.Single(item => item.AccountId == "joined").ActivatedAt);
        Assert.Null(page.Items.Single(item => item.AccountId == "pending").ActivatedAt);
    }

    [Fact]
    public async Task TrainerRepository_OnlySameGymTrainerPredicateCanChangeState()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var foreignGym = await app.CreateGymAsync();
        await SeedTrainerAsync(app, foreignGym, "foreign", true, false);
        var student = await app.CreateAccountAsync(gym, "student@example.invalid", "CorrectPassword1!", true);
        var admin = await app.CreateAccountAsync(gym, "admin@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        var global = await app.CreateGlobalAsync("global@example.invalid", "CorrectPassword1!");
        var before = await app.LogoutStateAsync();
        using var scope = app.Factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
        foreach (var enabled in new[] { false, true })
            foreach (var target in new[] { "foreign", "missing", student.Id, admin.Id, global })
                Assert.False(await repository.SetTrainerEnabledAsync(gym, target, enabled, default));
        Assert.False(await repository.SetTrainerEnabledAsync(int.MaxValue, "foreign", false, default));
        Assert.True(before == await app.LogoutStateAsync(), "DAL predicates must independently isolate role, gym and account.");
    }

    [Theory]
    [InlineData("gym-zero")]
    [InlineData("gym-negative")]
    [InlineData("offset-negative")]
    [InlineData("size-zero")]
    [InlineData("size-large")]
    public async Task TrainerRepository_InvalidListBounds_RejectBeforeDatabaseAccess(string scenario)
    {
        // Null context is intentional: all these guards must run before touching persistence.
        var repository = new AccountRepository(null!, null!, null!, new EphemeralDataProtectionProvider());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.ListTrainersAsync(
            scenario == "gym-zero" ? 0 : scenario == "gym-negative" ? -1 : 7,
            scenario == "offset-negative" ? -1 : 0, scenario == "size-zero" ? 0 : scenario == "size-large" ? 101 : 20, default));
    }

    [Theory]
    [InlineData("gym-zero")]
    [InlineData("gym-negative")]
    [InlineData("id-null")]
    [InlineData("id-blank")]
    [InlineData("id-long")]
    public async Task TrainerRepository_InvalidStateIdentifiers_RejectBeforeDatabaseAccess(string scenario)
    {
        var repository = new AccountRepository(null!, null!, null!, new EphemeralDataProtectionProvider());
        foreach (var enabled in new[] { false, true })
            await Assert.ThrowsAnyAsync<ArgumentException>(() => repository.SetTrainerEnabledAsync(
                scenario == "gym-zero" ? 0 : scenario == "gym-negative" ? -1 : 7,
                scenario == "id-null" ? null! : scenario == "id-blank" ? " " : scenario == "id-long" ? new string('x', 451) : "opaque", enabled, default));
    }

    [Fact]
    public async Task TrainerRepository_CancellationPropagatesWithoutAnyAccountMutation()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await SeedTrainerAsync(app, gym, "cancel", true, true);
        var before = await app.LogoutStateAsync();
        using var scope = app.Factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.ListTrainersAsync(gym, 0, 20, cancellation.Token));
        foreach (var enabled in new[] { false, true })
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.SetTrainerEnabledAsync(gym, "cancel", enabled, cancellation.Token));
        Assert.True(before == await app.LogoutStateAsync(), "Cancellation must not mutate accounts.");
    }

    [Fact]
    public async Task TrainerRepository_TransitionsPreserveLockoutAllIdentityFieldsOtherAccountsAndNoopStamps()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var id = new string('t', 450);
        await SeedTrainerAsync(app, gym, id, true, false);
        await SeedTrainerAsync(app, gym, "untouched", true, true);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var original = await db.Users.SingleAsync(u => u.Id == id);
        original.LockoutEnd = DateTimeOffset.UtcNow.AddDays(1);
        original.AccessFailedCount = 4;
        original.TwoFactorEnabled = true;
        original.PhoneNumber = "isolated-phone";
        original.PhoneNumberConfirmed = true;
        await db.SaveChangesAsync();
        var originalJson = JsonSerializer.Serialize(original);
        var otherJson = JsonSerializer.Serialize(await db.Users.AsNoTracking().SingleAsync(u => u.Id == "untouched"));
        var originalStamp = original.SecurityStamp;
        db.ChangeTracker.Clear();
        var repository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
        Assert.True(await repository.SetTrainerEnabledAsync(gym, id, false, default));
        var disabled = await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
        Assert.True(disabled.IsEnabled);
        Assert.Equal(originalStamp, disabled.SecurityStamp);
        Assert.Equal(original.ConcurrencyStamp, disabled.ConcurrencyStamp);
        Assert.True((await db.GymMemberships.AsNoTracking().SingleAsync(m => m.AccountId == id)).IsBlocked);
        Assert.True(await repository.SetTrainerEnabledAsync(gym, id, false, default));
        Assert.True(JsonSerializer.Serialize(disabled) == JsonSerializer.Serialize(await db.Users.AsNoTracking().SingleAsync(u => u.Id == id)), "Repeated disable must preserve both stamps and every field.");
        Assert.True(await repository.SetTrainerEnabledAsync(gym, id, true, default));
        var enabled = await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
        Assert.True(enabled.IsEnabled);
        Assert.Equal(disabled.SecurityStamp, enabled.SecurityStamp);
        Assert.Equal(disabled.ConcurrencyStamp, enabled.ConcurrencyStamp);
        Assert.False((await db.GymMemberships.AsNoTracking().SingleAsync(m => m.AccountId == id)).IsBlocked);
        Assert.True(await repository.SetTrainerEnabledAsync(gym, id, true, default));
        Assert.True(JsonSerializer.Serialize(enabled) == JsonSerializer.Serialize(await db.Users.AsNoTracking().SingleAsync(u => u.Id == id)), "Repeated enable must preserve both stamps and every field.");
        Assert.True(originalJson == JsonSerializer.Serialize(enabled), "Membership transitions must preserve every person field, including for locked pending people.");
        Assert.False(enabled.StudentAccessSuspended);
        Assert.Null(enabled.PasswordHash);
        Assert.False(enabled.EmailConfirmed);
        Assert.True(otherJson == JsonSerializer.Serialize(await db.Users.AsNoTracking().SingleAsync(u => u.Id == "untouched")), "Other Trainers must be untouched.");
        Assert.Empty(await db.Alumnos.ToListAsync());
        Assert.Empty(await db.ActivationInvitations.ToListAsync());
    }

    [Theory]
    [InlineData("change")]
    [InlineData("reset")]
    public async Task TrainerRepository_PersonPasswordWriter_CannotResurrectRevokedMembership(string operation)
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        await SeedTrainerAsync(app, gym, "stale", true, true);
        using var staleScope = app.Factory.Services.CreateScope();
        var users = staleScope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        var stale = await users.FindByIdAsync("stale");
        Assert.NotNull(stale);
        var token = operation == "reset" ? await users.GeneratePasswordResetTokenAsync(stale) : null;
        using (var writer = app.Factory.Services.CreateScope())
            Assert.True(await writer.ServiceProvider.GetRequiredService<IAccountRepository>().SetTrainerEnabledAsync(gym, stale.Id, false, default));
        // Membership revocation does not stale the person credential. A subsequent legitimate password write cannot change that membership.
        var result = operation == "reset" ? await users.ResetPasswordAsync(stale, token!, "NewPassword2!") :
            await users.ChangePasswordAsync(stale, "CorrectPassword1!", "NewPassword2!");
        Assert.True(result.Succeeded);
        using var verify = app.Factory.Services.CreateScope();
        var persisted = await verify.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.AsNoTracking().SingleAsync();
        Assert.True(persisted.IsEnabled);
        var membership = await verify.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.SingleAsync();
        Assert.True(membership.IsBlocked);
        Assert.False(membership.IsEnabled);
        Assert.True(await verify.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>().CheckPasswordAsync(persisted, "NewPassword2!"));
    }

    private sealed class TrainerCommands : DbCommandInterceptor
    {
        public List<string> Commands { get; } = new List<string>();
        public CancellationToken LastToken { get; private set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            LastToken = cancellationToken;
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            LastToken = cancellationToken;
            return ValueTask.FromResult(result);
        }
    }
}
