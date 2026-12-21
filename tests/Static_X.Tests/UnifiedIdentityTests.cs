using DAL;
using Entity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed class UnifiedIdentityTests
{
    [Fact]
    public async Task Gyms_PersistExplicitDisabledStateWithoutDisablingAnotherGym()
    {
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using (var db = fixture.Context())
        {
            db.Gimnasios.Add(new Gym { Id = 3, Name = "Disabled gym", IsEnabled = false });
            await db.SaveChangesAsync();
        }
        await using var check = fixture.Context();
        Assert.False((await check.Gimnasios.SingleAsync(g => g.Id == 3)).IsEnabled);
        Assert.True((await check.Gimnasios.SingleAsync(g => g.Id == 1)).IsEnabled);
        Assert.True((await check.Gimnasios.SingleAsync(g => g.Id == 2)).IsEnabled);
    }

    [Fact]
    public async Task Memberships_RejectEmptyRevocationRevision()
    {
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using var db = fixture.Context();
        db.Add(new GymMembership { AccountId = "person", GymId = 1, Role = AccountRole.Trainer, Revision = Guid.Empty });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(0, await db.GymMemberships.CountAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Memberships_RejectNonpositiveGymEvenWithExistingParent(int gymId)
    {
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using var db = fixture.Context();
        // Raw insertion distinguishes the zero key from EF's generated-key sentinel.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [Gimnasios] ([Id], [Nombre], [IsEnabled], [StudentEnrollmentFeeCents], [StudentCashDiscountBasisPoints])
            VALUES ({gymId}, 'Invalid parent', 1, 0, 0)
            """);
        var revision = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var error = await Assert.ThrowsAsync<SqliteException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO [GymMemberships] ([AccountId], [GymId], [Role], [IsEnabled], [IsAccepted], [IsBlocked], [StudentAccessSuspended], [Revision]) VALUES ('person', {gymId}, 'Trainer', 0, 0, 0, 0, {revision})"));
        Assert.Equal(275, error.SqliteExtendedErrorCode); // SQLITE_CONSTRAINT_CHECK, not a missing-parent failure.
        Assert.Equal(0, await db.GymMemberships.CountAsync());
    }

    [Fact]
    public async Task Memberships_EnforceOneRolePerPersonAndGym()
    {
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using (var db = fixture.Context())
        {
            db.Add(new GymMembership { AccountId = "person", GymId = 1, Role = AccountRole.Trainer });
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.Context())
        {
            db.Add(new GymMembership { AccountId = "person", GymId = 1, Role = AccountRole.Student });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using var check = fixture.Context();
        var stored = await check.Set<GymMembership>().SingleAsync();
        Assert.Equal(AccountRole.Trainer, stored.Role);
        Assert.False(stored.IsEnabled);
    }

    [Theory]
    [InlineData(4 /* AccountRole.SuperAdmin */)]
    public async Task Memberships_RejectPlatformAndUnknownRoles(int roleValue)
    {
        var role = (AccountRole)roleValue;
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using var db = fixture.Context();
        db.Add(new GymMembership { AccountId = "person", GymId = 1, Role = role });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(0, await db.Set<GymMembership>().CountAsync());
    }

    [Theory]
    [InlineData(1 /* AccountRole.GymAdmin */)]
    [InlineData(2 /* AccountRole.Trainer */)]
    [InlineData(3 /* AccountRole.Student */)]
    public async Task Memberships_AcceptEachTenantRoleWithoutEnablingAccess(int roleValue)
    {
        var role = (AccountRole)roleValue;
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using (var db = fixture.Context())
        {
            db.Add(new GymMembership { AccountId = "person", GymId = 1, Role = role });
            await db.SaveChangesAsync();
        }
        await using var check = fixture.Context();
        var stored = await check.Set<GymMembership>().SingleAsync();
        Assert.Equal(role, stored.Role);
        Assert.False(stored.IsEnabled);
        Assert.False(stored.StudentAccessSuspended);
        Assert.NotEqual(Guid.Empty, stored.Revision);
    }

    [Theory]
    [InlineData("missing", 1)]
    [InlineData("person", 999)]
    public async Task Memberships_RejectMissingOwners(string accountId, int gymId)
    {
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using var db = fixture.Context();
        db.Add(new GymMembership { AccountId = accountId, GymId = gymId, Role = AccountRole.Trainer });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(0, await db.Set<GymMembership>().CountAsync());
    }

    [Fact]
    public async Task Memberships_RestrictDeletionOfPersonAndGym()
    {
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using (var db = fixture.Context())
        {
            db.Add(new GymMembership { AccountId = "person", GymId = 2, Role = AccountRole.Student });
            await db.SaveChangesAsync();
        }
        await using var check = fixture.Context();
        await Assert.ThrowsAsync<SqliteException>(() => check.Users.Where(u => u.Id == "person").ExecuteDeleteAsync());
        // The credential belongs to legacy gym 1; only the membership protects gym 2.
        await Assert.ThrowsAsync<SqliteException>(() => check.Gimnasios.Where(g => g.Id == 2).ExecuteDeleteAsync());
        Assert.Equal(1, await check.Set<GymMembership>().CountAsync());
        Assert.Equal(2, await check.Gimnasios.CountAsync());
        Assert.Equal(1, await check.Users.CountAsync());
    }

    [Theory]
    [InlineData(2 /* AccountRole.Trainer */, false)]
    [InlineData(1 /* AccountRole.GymAdmin */, false)]
    [InlineData(3 /* AccountRole.Student */, true)]
    public async Task Memberships_RejectInvalidStudentSuspension(int roleValue, bool enabled)
    {
        var role = (AccountRole)roleValue;
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using var db = fixture.Context();
        db.Add(new GymMembership
        {
            AccountId = "person",
            GymId = 1,
            Role = role,
            IsEnabled = enabled,
            StudentAccessSuspended = true
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(0, await db.Set<GymMembership>().CountAsync());
    }

    [Fact]
    public async Task Memberships_PersistIndependentGymStateWithoutChangingCredentials()
    {
        var firstRevision = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var secondRevision = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var revokedRevision = Guid.Parse("33333333-3333-3333-3333-333333333333");
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using (var db = fixture.Context())
        {
            db.AddRange(
                new GymMembership
                {
                    AccountId = "person",
                    GymId = 1,
                    Role = AccountRole.Trainer,
                    IsEnabled = true,
                    Revision = firstRevision
                },
                new GymMembership
                {
                    AccountId = "person",
                    GymId = 2,
                    Role = AccountRole.Student,
                    IsEnabled = false,
                    StudentAccessSuspended = true,
                    Revision = secondRevision
                });
            await db.SaveChangesAsync();
        }
        await using (var db = fixture.Context())
        {
            var target = await db.Set<GymMembership>().SingleAsync(m => m.GymId == 1);
            target.IsEnabled = false;
            target.Revision = revokedRevision;
            await db.SaveChangesAsync();
        }
        await using var check = fixture.Context();
        var memberships = await check.Set<GymMembership>().OrderBy(m => m.GymId).ToArrayAsync();
        Assert.Equal(2, memberships.Length);
        Assert.False(memberships[0].IsEnabled);
        Assert.Equal(revokedRevision, memberships[0].Revision);
        Assert.True(memberships[1].StudentAccessSuspended);
        Assert.Equal(AccountRole.Student, memberships[1].Role);
        Assert.Equal(secondRevision, memberships[1].Revision);
        var person = await check.Users.SingleAsync();
        Assert.Equal("credential-stamp", person.SecurityStamp);
        Assert.Equal("credential-concurrency", person.ConcurrencyStamp);
        Assert.Equal("credential-hash", person.PasswordHash);
        Assert.True(person.IsEnabled);
    }

    [Fact]
    public async Task Memberships_RejectStaleRevisionWrites()
    {
        await using var fixture = await MembershipDatabase.CreateAsync();
        await using (var db = fixture.Context())
        {
            db.Add(new GymMembership { AccountId = "person", GymId = 1, Role = AccountRole.Trainer, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        await using var first = fixture.Context();
        await using var stale = fixture.Context();
        var winner = await first.Set<GymMembership>().SingleAsync();
        var loser = await stale.Set<GymMembership>().SingleAsync();
        winner.IsEnabled = false;
        winner.Revision = Guid.NewGuid();
        await first.SaveChangesAsync();
        loser.StudentAccessSuspended = false;
        loser.Revision = Guid.NewGuid();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
        await using var check = fixture.Context();
        var current = await check.Set<GymMembership>().SingleAsync();
        Assert.False(current.IsEnabled);
        Assert.Equal(winner.Revision, current.Revision);
    }

    private sealed class MembershipDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection;

        private MembershipDatabase(SqliteConnection connection)
        {
            this.connection = connection;
        }

        public StaticXDbContext Context() => new(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options);

        public static async Task<MembershipDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
            await connection.OpenAsync();
            var fixture = new MembershipDatabase(connection);
            await using var db = fixture.Context();
            await db.Database.EnsureCreatedAsync();
            db.Gimnasios.AddRange(new Gym { Id = 1, Name = "First gym", IsEnabled = true },
                new Gym { Id = 2, Name = "Second gym", IsEnabled = true });
            db.Users.Add(new IdentityAccount
            {
                Id = "person",
                UserName = "person",
                Email = "person@example.invalid",
                NormalizedEmail = "PERSON@EXAMPLE.INVALID",
                GymId = 1,
                Role = AccountRole.Trainer,
                EmailConfirmed = true,
                PasswordHash = "credential-hash",
                SecurityStamp = "credential-stamp",
                ConcurrencyStamp = "credential-concurrency"
            });
            await db.SaveChangesAsync();
            return fixture;
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }
}
