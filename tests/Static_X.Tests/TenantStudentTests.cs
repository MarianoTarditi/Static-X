using BLL;
using BLL.DTOs.Gyms;
using BLL.DTOs.Students;
using BLL.Exceptions;
using DAL;
using DAL.Repositories.Implementation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed class TenantStudentTests
{
    [Fact]
    public async Task Add_RejectsDuplicateEmailWithinSameGym()
    {
        await using var db = await TestDatabase.CreateAsync();
        var gym = await new GymService(new GymRepository(db.Context), TestMapper.Instance).AddAsync(new CreateGymRequest("First"));
        var students = new StudentService(new StudentRepository(db.Context), TestMapper.Instance, null, TestDni.Lookup);
        await students.AddAsync(gym.Id, new CreateStudentRequest { Nombre = "Ana", Apellido = "Smith", Email = "ana@example.com", Dni = TestDni.Next() });

        await Assert.ThrowsAsync<StudentEmailConflictException>(() =>
            students.AddAsync(gym.Id, new CreateStudentRequest { Nombre = "Ben", Apellido = "Jones", Email = " ANA@EXAMPLE.COM ", Dni = TestDni.Next() }));
    }

    [Fact]
    public async Task Add_RejectsMissingGymAndBlankStudentFields()
    {
        await using var db = await TestDatabase.CreateAsync();
        var students = new StudentService(new StudentRepository(db.Context), TestMapper.Instance, null, TestDni.Lookup);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => students.AddAsync(0, new CreateStudentRequest { Nombre = "Ana", Apellido = "Smith", Email = "a@b.com", Dni = TestDni.Next() }));
        await Assert.ThrowsAsync<ArgumentException>(() => students.AddAsync(1, new CreateStudentRequest { Nombre = "  ", Apellido = "Smith", Email = "a@b.com", Dni = TestDni.Next() }));
        await Assert.ThrowsAsync<DbUpdateException>(() => students.AddAsync(999, new CreateStudentRequest { Nombre = "Ana", Apellido = "Smith", Email = "a@b.com", Dni = TestDni.Next() }));
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        public StaticXDbContext Context { get; }

        private TestDatabase(SqliteConnection connection, StaticXDbContext context)
        {
            this.connection = connection;
            Context = context;
        }

        public static async Task<TestDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA foreign_keys=ON;";
                await command.ExecuteNonQueryAsync();
            }
            var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options);
            await context.Database.EnsureCreatedAsync();
            return new TestDatabase(connection, context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
