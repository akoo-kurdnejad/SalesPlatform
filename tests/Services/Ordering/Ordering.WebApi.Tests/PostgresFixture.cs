using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.DataAccess;

namespace Ordering.WebApi.Tests;

/// <summary>
/// PostgreSQL integration tests run only when ORDERING_TEST_CONNECTION points at a disposable database whose name ends
/// with "_Tests" (it is dropped and re-created from the migrations once per test run). Example:
///   $env:ORDERING_TEST_CONNECTION="Host=localhost;Port=5433;Database=Ordering_DB_Tests;Username=postgres;Password=..."
/// Phase 1 / T2 replaces this with Testcontainers.
/// </summary>
internal static class PostgresTestSettings
{
    public const string EnvironmentVariable = "ORDERING_TEST_CONNECTION";

    public static string? ConnectionString => Environment.GetEnvironmentVariable(EnvironmentVariable);

    public static string? SkipReason =>
        string.IsNullOrWhiteSpace(ConnectionString) ? $"Set {EnvironmentVariable} to run PostgreSQL integration tests." : null;
}

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute() => Skip = PostgresTestSettings.SkipReason;
}

public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute() => Skip = PostgresTestSettings.SkipReason;
}

/// <summary>All PostgreSQL test classes share one database, so they run in one non-parallel collection.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PostgresCollection : ICollectionFixture<PostgresApiFactory>
{
    public const string Name = "PostgreSQL";
}

public sealed class PostgresApiFactory : WebApplicationFactory<Program>
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _databaseReady;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        if (PostgresTestSettings.ConnectionString is not null)
            builder.UseSetting("ConnectionStrings:OrderingDatabase", PostgresTestSettings.ConnectionString);
    }

    /// <summary>Drops and re-creates the test database from the real migration chain, once per test run.</summary>
    public async Task EnsureDatabaseAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_databaseReady)
                return;

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            if (!db.Database.GetDbConnection().Database.EndsWith("_Tests", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to drop a database whose name does not end with '_Tests'.");

            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
            _databaseReady = true;
        }
        finally
        {
            _gate.Release();
        }
    }
}
