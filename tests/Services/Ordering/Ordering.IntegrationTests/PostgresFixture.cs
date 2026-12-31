using System.Diagnostics;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry.Trace;
using Ordering.IntegrationTests.Infrastructure;
using Serilog.Core;
using Ordering.DataAccess;
using Respawn;
using Respawn.Graph;
using Testcontainers.PostgreSql;

namespace Ordering.IntegrationTests;

/// <summary>
/// One PostgreSQL container for the whole test run (every class in <see cref="PostgresCollection"/> shares it).
/// The database is created from the real migration chain once; <see cref="ResetDatabaseAsync"/> empties the
/// "Ordering" schema (except the migrations history) before each test.
/// Requires Docker. Without it every test in the collection fails with an explanatory message — never a silent skip.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    /// <summary>Same image as deploy/docker-compose.yml.</summary>
    public const string Image = "postgres:17-alpine";

    /// <summary>Unique per run, so a test can prove that the password never reaches a log or a span.</summary>
    public static readonly string Password = $"pw{Guid.NewGuid():N}";

    private PostgreSqlContainer? _container;
    private Respawner? _respawner;

    public OrderingApiFactory Factory { get; private set; } = default!;

    public string ConnectionString => _container?.GetConnectionString()
        ?? throw new InvalidOperationException("The PostgreSQL container has not been started.");

    public async Task InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(Image)
                .WithDatabase("Ordering_DB_Tests")
                .WithPassword(Password)
                .Build();

            await _container.StartAsync();
        }
        catch (DockerUnavailableException ex)
        {
            throw new InvalidOperationException(
                "PostgreSQL integration tests need Docker, but no Docker engine is reachable. " +
                "Start Docker Desktop (Linux containers) or make sure the CI runner has Docker, then run the tests again. " +
                $"Image used: {Image}.", ex);
        }

        Factory = new OrderingApiFactory(ConnectionString);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            await db.Database.MigrateAsync();   // the real migration chain, from scratch
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["Ordering"],
            TablesToIgnore = [new Table("Ordering", "__EFMigrationsHistory")]
        });
    }

    /// <summary>Deletes all rows in the "Ordering" schema except the migrations history.</summary>
    public async Task ResetDatabaseAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();

        if (_container is not null)
            await _container.DisposeAsync();
    }
}

/// <summary>The real WebApi host (Autofac, interceptors, handlers) pointed at the test container.</summary>
public sealed class OrderingApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");   // no user-secrets, no startup migrations
        builder.UseSetting("ConnectionStrings:OrderingDatabase", connectionString);
        builder.UseSetting("Observability:TraceSamplingRatio", "1");
    }

    /// <summary>
    /// A host on the same container and database with test-only EF interceptors and, optionally, captured logs.
    /// The caller disposes it. No second container: it shares the collection's database.
    /// </summary>
    public WebApplicationFactory<Program> WithTestHooks(CapturingLogSink? logs = null, params IInterceptor[] interceptors) =>
        WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.ConfigureDbContext<OrderingDbContext>(options => options.AddInterceptors(interceptors));
            if (logs is not null)
                services.AddSingleton<ILogEventSink>(logs);
        }));

    /// <summary>
    /// A host on the same database whose spans go to <paramref name="spans"/> and whose Serilog events go to
    /// <paramref name="logs"/>, with extra settings (for example lower log levels). The caller disposes it.
    /// </summary>
    public WebApplicationFactory<Program> WithTelemetry(
        CapturingLogSink logs, ICollection<Activity> spans, IReadOnlyDictionary<string, string?>? settings = null) =>
        WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
                builder.UseSetting(key, value);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ILogEventSink>(logs);
                services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(spans));
            });
        });
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "PostgreSQL";
}

/// <summary>
/// Base class for PostgreSQL tests: every test starts with an empty "Ordering" schema, so assertions can count
/// all rows instead of filtering for the ones the test created.
/// </summary>
[Collection(PostgresCollection.Name)]
public abstract class PostgresTestBase(PostgresFixture fixture) : IAsyncLifetime
{
    protected PostgresFixture Fixture { get; } = fixture;

    protected OrderingApiFactory Factory => Fixture.Factory;

    public Task InitializeAsync() => Fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;
}
