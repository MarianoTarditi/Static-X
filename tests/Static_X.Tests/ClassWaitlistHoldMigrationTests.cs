using DAL;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassWaitlistHoldMigrationTests
{
    private const string Before = "20261205000000_AddClassWaitlist";
    private const string Current = "20261206000000_AddClassWaitlistHolds";
    private static readonly DateTimeOffset Issued = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void Migration_AddsOfferStorageWithoutRewritingExistingEntries(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        Assert.True(assembly.Migrations.TryGetValue(Current, out var migrationType), $"Missing migration {Current}.");
        var migration = assembly.CreateMigration(migrationType, db.Database.ProviderName!);
        Assert.Equal(8, migration.UpOperations.Count);
        Assert.Equal("CK_ClassWaitlistEntries_Closure", Assert.IsType<DropCheckConstraintOperation>(migration.UpOperations[0]).Name);
        Assert.Equal("AK_ClassWaitlistEntries_GymId_ClassId_StudentId_Id", Assert.IsType<AddUniqueConstraintOperation>(migration.UpOperations[1]).Name);
        Assert.Equal("ClassWaitlistEntries", Assert.IsType<AddCheckConstraintOperation>(migration.UpOperations[2]).Table);
        var table = Assert.IsType<CreateTableOperation>(migration.UpOperations[3]);
        Assert.Equal("ClassWaitlistHolds", table.Name);
        Assert.Equal("Id", Assert.Single(table.PrimaryKey!.Columns));
        Assert.Equal(new[] { "ClassId", "ClosedAt", "ClosureReason", "EntryId", "ExpiresAt", "GymId", "Id", "IssuedAt", "StudentId" },
            table.Columns.Select(column => column.Name).Order());
        Assert.Equal(new[] { "ClosedAt", "ClosureReason" }, table.Columns.Where(column => column.IsNullable).Select(column => column.Name).Order());
        Assert.Equal(ReferentialAction.Restrict, Assert.Single(table.ForeignKeys).OnDelete);
        Assert.All(migration.UpOperations.Skip(4), operation => Assert.Equal(table.Name, Assert.IsType<CreateIndexOperation>(operation).Table));

        var migrator = db.GetService<IMigrator>();
        var sql = migrator.GenerateScript(Before, Current, options);
        Assert.Contains("ALTER TABLE [ClassWaitlistEntries] DROP CONSTRAINT [CK_ClassWaitlistEntries_Closure]", sql);
        Assert.Contains("CONSTRAINT [AK_ClassWaitlistEntries_GymId_ClassId_StudentId_Id] UNIQUE ([GymId], [ClassId], [StudentId], [Id])", sql);
        Assert.Contains("CHECK (([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4, 5, 6)))", sql);
        Assert.Contains("[IssuedAt] datetimeoffset NOT NULL", sql);
        Assert.Contains("[ExpiresAt] datetimeoffset NOT NULL", sql);
        Assert.Contains("FOREIGN KEY ([GymId], [ClassId], [StudentId], [EntryId]) REFERENCES [ClassWaitlistEntries] ([GymId], [ClassId], [StudentId], [Id]) ON DELETE NO ACTION", sql);
        Assert.Contains("CONSTRAINT [CK_ClassWaitlistHolds_Duration] CHECK ([ExpiresAt] > [IssuedAt])", sql);
        Assert.Contains("CONSTRAINT [CK_ClassWaitlistHolds_Closure] CHECK (([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosedAt] >= [IssuedAt] AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4)))", sql);
        Assert.Contains("CREATE UNIQUE INDEX [IX_ClassWaitlistHolds_EntryId] ON [ClassWaitlistHolds] ([EntryId]) WHERE [ClosedAt] IS NULL", sql);
        Assert.Contains("CREATE UNIQUE INDEX [IX_ClassWaitlistHolds_GymId_ClassId_StudentId] ON [ClassWaitlistHolds] ([GymId], [ClassId], [StudentId]) WHERE [ClosedAt] IS NULL", sql);
        Assert.Contains("CREATE INDEX [IX_ClassWaitlistHolds_GymId_ExpiresAt_Id] ON [ClassWaitlistHolds] ([GymId], [ExpiresAt], [Id]) WHERE [ClosedAt] IS NULL", sql);
        Assert.Contains("CREATE INDEX [IX_ClassWaitlistHolds_GymId_ClassId_StudentId_EntryId] ON [ClassWaitlistHolds] ([GymId], [ClassId], [StudentId], [EntryId])", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.DoesNotContain("INSERT INTO [ClassWaitlistHolds]", sql);
        Assert.DoesNotContain("UPDATE [ClassWaitlistEntries]", sql);
        const string message = "The AddClassWaitlistHolds migration is forward-only.";
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migration.DownOperations).Message);
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migrator.GenerateScript(Current, Before, options)).Message);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Theory]
    [InlineData("gym")]
    [InlineData("class")]
    [InlineData("student")]
    [InlineData("entry")]
    public void RelationalStorage_RejectsMismatchedQueueScopeAndRestrictsEntryDeletion(string mismatch)
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        using var db = ClassWaitlistMigrationTests.CreateFixture(connection, out var localClass, out var foreignClass);
        var entryId = AddEntry(db, localClass, 1);
        Assert.Equal(787, Assert.Throws<SqliteException>(() => InsertHold(db, mismatch == "entry" ? Guid.NewGuid() : entryId,
            mismatch == "gym" ? 2 : 1, mismatch == "class" ? foreignClass : localClass, mismatch == "student" ? 2 : 1,
            Issued.AddMinutes(30))).SqliteExtendedErrorCode);
        Assert.Equal(0L, HoldCount(db));
        Assert.Equal(1, InsertHold(db, entryId, 1, localClass, 1, Issued.AddMinutes(30)));
        // SQLite implements ON DELETE RESTRICT with a trigger.
        Assert.Equal(1811, Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlInterpolated(
            $"DELETE FROM ClassWaitlistEntries WHERE Id = {entryId}")).SqliteExtendedErrorCode);
        Assert.Equal(1L, HoldCount(db));
        Assert.Equal(1L, db.Database.SqlQuery<long>($"SELECT COUNT(*) AS Value FROM ClassWaitlistEntries WHERE Id = {entryId}").Single());
    }

    [Theory]
    [InlineData(0, null, null)]
    [InlineData(-1, null, null)]
    [InlineData(1, null, 1)]
    [InlineData(1, 0, null)]
    [InlineData(1, 0, 5)]
    [InlineData(1, -1, 1)]
    public void RelationalStorage_RejectsInvalidDurationOrClosure(int deadlineMinutes, int? closureMinutes, int? reason)
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        using var db = ClassWaitlistMigrationTests.CreateFixture(connection, out var localClass, out _);
        var entryId = AddEntry(db, localClass, 1);
        Assert.Equal(275, Assert.Throws<SqliteException>(() => InsertHold(db, entryId, 1, localClass, 1,
            Issued.AddMinutes(deadlineMinutes), closureMinutes is int minutes ? Issued.AddMinutes(minutes) : null, reason)).SqliteExtendedErrorCode);
        Assert.Equal(0L, HoldCount(db));
        Assert.Equal(1L, db.Database.SqlQuery<long>($"SELECT COUNT(*) AS Value FROM ClassWaitlistEntries WHERE Id = {entryId} AND ClosedAt IS NULL").Single());
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 5)]
    [InlineData(3, 6)]
    [InlineData(4, 2)]
    public void RelationalStorage_RetainsClosedHistoryAndAllowsLaterOpenHold(int holdReason, int queueReason)
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        using var db = ClassWaitlistMigrationTests.CreateFixture(connection, out var localClass, out _);
        var priorEntry = AddEntry(db, localClass, 1);
        var closed = Issued.AddMinutes(1);
        Assert.Equal(1, InsertHold(db, priorEntry, 1, localClass, 1, closed));
        Assert.Equal(1, db.Database.ExecuteSqlInterpolated($"UPDATE ClassWaitlistEntries SET ClosedAt = {closed}, ClosureReason = {queueReason} WHERE Id = {priorEntry}"));
        var laterEntry = AddEntry(db, localClass, 2);
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => InsertHold(db, priorEntry, 1, localClass, 1, closed)).SqliteExtendedErrorCode);
        Assert.Equal(2067, Assert.Throws<SqliteException>(() => InsertHold(db, laterEntry, 1, localClass, 1, closed)).SqliteExtendedErrorCode);
        Assert.Equal(1L, HoldCount(db));
        Assert.Equal(1, db.Database.ExecuteSqlInterpolated($"UPDATE ClassWaitlistHolds SET ClosedAt = {closed}, ClosureReason = {holdReason} WHERE EntryId = {priorEntry}"));
        Assert.Equal(1, InsertHold(db, laterEntry, 1, localClass, 1, Issued.AddMinutes(30)));
        Assert.Equal(2L, HoldCount(db));
        Assert.Equal(1L, db.Database.SqlQuery<long>($"SELECT COUNT(*) AS Value FROM ClassWaitlistHolds WHERE EntryId = {priorEntry} AND ClosedAt = {closed} AND ClosureReason = {holdReason}").Single());
        Assert.Equal(1L, db.Database.SqlQuery<long>($"SELECT COUNT(*) AS Value FROM ClassWaitlistHolds WHERE EntryId = {laterEntry} AND ClosedAt IS NULL AND ClosureReason IS NULL").Single());
        Assert.Equal(new long[] { 1, 2 }, db.Database.SqlQuery<long>($"SELECT Sequence AS Value FROM ClassWaitlistEntries WHERE ClassId = {localClass} ORDER BY Sequence").ToArray());
    }

    private static Guid AddEntry(StaticXDbContext db, Guid classId, long sequence)
    {
        var entryId = Guid.NewGuid();
        Assert.Equal(1, db.Database.ExecuteSqlInterpolated($"""
            INSERT INTO ClassWaitlistEntries (Id, GymId, ClassId, StudentId, Sequence, EnqueuedAt)
            VALUES ({entryId}, {1}, {classId}, {1}, {sequence}, {Issued})
            """));
        return entryId;
    }

    private static int InsertHold(StaticXDbContext db, Guid entryId, int gymId, Guid classId, int studentId,
        DateTimeOffset expires, DateTimeOffset? closed = null, int? reason = null) => db.Database.ExecuteSqlInterpolated($"""
        INSERT INTO ClassWaitlistHolds (Id, GymId, ClassId, StudentId, EntryId, IssuedAt, ExpiresAt, ClosedAt, ClosureReason)
        VALUES ({Guid.NewGuid()}, {gymId}, {classId}, {studentId}, {entryId}, {Issued}, {expires}, {closed}, {reason})
        """);

    private static long HoldCount(StaticXDbContext db) => db.Database.SqlQuery<long>($"SELECT COUNT(*) AS Value FROM ClassWaitlistHolds").Single();
}
