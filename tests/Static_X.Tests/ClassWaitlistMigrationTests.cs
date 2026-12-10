using DAL;
using Entity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassWaitlistMigrationTests
{
    private const string Before = "20261204000000_AddClassBookings";
    private const string Current = "20261205000000_AddClassWaitlist";
    private static readonly DateTimeOffset EnqueuedAt = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void Migration_AddsOnlyTenantBoundWaitlistStorageAndRefusesRollback(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        Assert.True(assembly.Migrations.TryGetValue(Current, out var migrationType), $"Missing migration {Current}.");
        var migration = assembly.CreateMigration(migrationType, db.Database.ProviderName!);
        var table = Assert.IsType<CreateTableOperation>(migration.UpOperations[0]);
        Assert.Equal("ClassWaitlistEntries", table.Name);
        Assert.Equal("Id", Assert.Single(table.PrimaryKey!.Columns));
        Assert.Equal(new[] { "ClassId", "ClosedAt", "ClosureReason", "EnqueuedAt", "GymId", "Id", "Sequence", "StudentId" },
            table.Columns.Select(column => column.Name).Order());
        Assert.Equal(new[] { "ClosedAt", "ClosureReason" }, table.Columns.Where(column => column.IsNullable).Select(column => column.Name).Order());
        Assert.Equal("bigint", Assert.Single(table.Columns, column => column.Name == "Sequence").ColumnType);
        Assert.Collection(table.ForeignKeys,
            fk => AssertForeignKey(fk, "Alumnos", "StudentId", "GimnasioId"),
            fk => AssertForeignKey(fk, "GymClassSessions", "ClassId", "GymId"));
        var indexes = migration.UpOperations.Skip(1).Select(Assert.IsType<CreateIndexOperation>).ToArray();
        Assert.Equal(4, indexes.Length);
        Assert.All(indexes, index => Assert.Equal(table.Name, index.Table));
        Assert.Contains(indexes, index => index.IsUnique && index.Columns.SequenceEqual(new[] { "GymId", "ClassId", "StudentId" }) && index.Filter == "[ClosedAt] IS NULL");
        Assert.Contains(indexes, index => index.IsUnique && index.Columns.SequenceEqual(new[] { "GymId", "ClassId", "Sequence" }) && index.Filter is null);
        Assert.Contains(indexes, index => !index.IsUnique && index.Columns.SequenceEqual(new[] { "GymId", "ClassId", "ClosedAt", "Sequence" }));

        var migrator = db.GetService<IMigrator>();
        var sql = migrator.GenerateScript(Before, Current, options);
        Assert.Contains("FOREIGN KEY ([GymId], [ClassId]) REFERENCES [GymClassSessions] ([GymId], [Id]) ON DELETE NO ACTION", sql);
        Assert.Contains("FOREIGN KEY ([GymId], [StudentId]) REFERENCES [Alumnos] ([GimnasioId], [Id]) ON DELETE NO ACTION", sql);
        Assert.Contains("CREATE UNIQUE INDEX [IX_ClassWaitlistEntries_GymId_ClassId_StudentId] ON [ClassWaitlistEntries] ([GymId], [ClassId], [StudentId]) WHERE [ClosedAt] IS NULL", sql);
        Assert.Contains("CREATE UNIQUE INDEX [IX_ClassWaitlistEntries_GymId_ClassId_Sequence] ON [ClassWaitlistEntries] ([GymId], [ClassId], [Sequence])", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.DoesNotContain("INSERT INTO [ClassWaitlistEntries]", sql);
        const string message = "The AddClassWaitlist migration is forward-only.";
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migration.DownOperations).Message);
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migrator.GenerateScript(Current, Before, options)).Message);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RelationalStorage_RejectsAForeignClassOrStudentWithoutPersistingAnEntry(bool foreignClass)
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        using var db = CreateFixture(connection, out var localClass, out var foreignGymClass);
        Assert.Equal(787, Assert.Throws<SqliteException>(() => Insert(db, foreignClass ? foreignGymClass : localClass,
            foreignClass ? 1 : 3, 1)).SqliteExtendedErrorCode);
        Assert.Empty(ReadActiveSequence(db, localClass));
        Assert.Empty(ReadActiveSequence(db, foreignGymClass));
        Assert.Equal(1, Insert(db, localClass, 1, 1));
        Assert.Equal(new long[] { 1 }, ReadActiveSequence(db, localClass));
    }

    [Fact]
    public void RelationalStorage_UsesStablePerClassSequenceAndKeepsClosedHistoryWhenRejoining()
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        using var db = CreateFixture(connection, out var localClass, out _);
        // All joins use the same timestamp. Only the sequence determines queue order.
        Assert.Equal(1, Insert(db, localClass, 1, 10));
        Assert.Equal(1, Insert(db, localClass, 2, 20));
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => Insert(db, localClass, 1, 30)).SqliteExtendedErrorCode);
        Assert.Equal(new long[] { 10, 20 }, ReadActiveSequence(db, localClass));
        Assert.Equal(1, db.Database.ExecuteSqlInterpolated($"UPDATE ClassWaitlistEntries SET ClosedAt = {EnqueuedAt.AddMinutes(1)}, ClosureReason = {1} WHERE Sequence = {10}"));
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => Insert(db, localClass, 1, 10)).SqliteExtendedErrorCode);
        Assert.Equal(new long[] { 20 }, ReadActiveSequence(db, localClass));
        Assert.Equal(1, Insert(db, localClass, 1, 30));
        Assert.Equal(new long[] { 20, 30 }, ReadActiveSequence(db, localClass));
        var history = db.Database.SqlQuery<long>($"SELECT Sequence AS Value FROM ClassWaitlistEntries WHERE ClassId = {localClass} AND StudentId = {1} AND ClosureReason = {1} AND ClosedAt IS NOT NULL");
        Assert.Equal(10L, Assert.Single(history));

        var anotherClass = Guid.NewGuid();
        db.GymClassSessions.Add(CreateClass(anotherClass, 1));
        db.SaveChanges();
        Assert.Equal(1, Insert(db, anotherClass, 1, 10));
        Assert.Equal(new long[] { 10 }, ReadActiveSequence(db, anotherClass));
        Assert.Equal(new long[] { 20, 30 }, ReadActiveSequence(db, localClass));
    }

    [Theory]
    [InlineData(0, false, null)]
    [InlineData(1, false, 1)]
    [InlineData(1, true, null)]
    [InlineData(1, true, 7)]
    public void RelationalStorage_RejectsInvalidSequenceOrClosureState(int sequence, bool closed, int? reason)
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        using var db = CreateFixture(connection, out var localClass, out _);
        Assert.Equal(275, Assert.Throws<SqliteException>(() => Insert(db, localClass, 1, sequence,
            closed ? EnqueuedAt.AddMinutes(1) : null, reason)).SqliteExtendedErrorCode);
        Assert.Empty(db.Database.SqlQuery<long>($"SELECT Sequence AS Value FROM ClassWaitlistEntries"));
    }

    internal static StaticXDbContext CreateFixture(SqliteConnection connection, out Guid localClass, out Guid foreignClass)
    {
        connection.Open();
        var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        db.Gimnasios.AddRange(new Gym { Id = 1, Name = "Local" }, new Gym { Id = 2, Name = "Foreign" });
        db.Users.Add(new IdentityAccount { Id = "trainer", Email = "trainer@example.test", NormalizedEmail = "TRAINER@EXAMPLE.TEST" });
        db.Set<GymMembership>().AddRange(new GymMembership { GymId = 1, AccountId = "trainer", Role = AccountRole.Trainer },
            new GymMembership { GymId = 2, AccountId = "trainer", Role = AccountRole.Trainer });
        db.Alumnos.AddRange(new Student { Id = 1, GymId = 1, Email = "one@example.test" },
            new Student { Id = 2, GymId = 1, Email = "two@example.test" }, new Student { Id = 3, GymId = 2, Email = "three@example.test" });
        localClass = Guid.NewGuid();
        foreignClass = Guid.NewGuid();
        db.GymClassSessions.AddRange(CreateClass(localClass, 1), CreateClass(foreignClass, 2));
        db.SaveChanges();
        return db;
    }

    private static GymClassSession CreateClass(Guid id, int gymId) => new()
    {
        Id = id, GymId = gymId, TrainerAccountId = "trainer", Name = "Class", Capacity = 1,
        StartsAt = EnqueuedAt.AddHours(1), EndsAt = EnqueuedAt.AddHours(2), Revision = Guid.NewGuid()
    };

    private static int Insert(StaticXDbContext db, Guid classId, int studentId, long sequence,
        DateTimeOffset? closedAt = null, int? reason = null) => db.Database.ExecuteSqlInterpolated($"""
        INSERT INTO ClassWaitlistEntries (Id, GymId, ClassId, StudentId, Sequence, EnqueuedAt, ClosedAt, ClosureReason)
        VALUES ({Guid.NewGuid()}, {1}, {classId}, {studentId}, {sequence}, {EnqueuedAt}, {closedAt}, {reason})
        """);

    private static long[] ReadActiveSequence(StaticXDbContext db, Guid classId) => db.Database.SqlQuery<long>($"""
        SELECT Sequence AS Value FROM ClassWaitlistEntries WHERE ClassId = {classId} AND ClosedAt IS NULL ORDER BY Sequence
        """).ToArray();

    private static void AssertForeignKey(AddForeignKeyOperation fk, string table, string column, string gymColumn)
    {
        Assert.Equal(table, fk.PrincipalTable);
        Assert.Equal(new[] { "GymId", column }, fk.Columns);
        Assert.Equal(new[] { gymColumn, "Id" }, fk.PrincipalColumns);
        Assert.Equal(ReferentialAction.Restrict, fk.OnDelete);
    }
}
