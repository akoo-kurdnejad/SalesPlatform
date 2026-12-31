using Autofac;
using Autofac.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Ordering.DataAccess;
using Ordering.DataAccess.Ef;
using Ordering.WebApi.Endpoints.Orders;
using Ordering.WebApi.ErrorHandling;
using Ordering.WebApi.Http;
using Ordering.WebApi.Observability;
using Ordering.WebApi.OpenApi;
using Ordering.WebApi.Extensions;
using Serilog;

// Bootstrap logger: only for failures before the host's own logger exists (ADR-0014).
Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // ADR-0014: OpenTelemetry traces and metrics, Serilog logs, one OTLP endpoint (or none).
    builder.AddOrderingObservability();

    // ADR-0017: Minimal API, problem+json for every error.
    builder.Services.AddOrderingProblemDetails();
    builder.Services.AddOpenApi(options => options
        .AddOperationTransformer<InternalEndpointTransformer>()
        .AddOperationTransformer<OrderContractTransformer>());

    #region Configuration
    // Handlers take TimeProvider instead of DateTime.UtcNow; tests can swap in a fake clock.
    builder.Services.AddSingleton(TimeProvider.System);

    builder.Services.AddOrderingDataAccessEf(builder.Configuration);

    var connectionString = builder.Configuration.GetConnectionString("OrderingDatabase")!;
    builder.Services.AddHealthChecks().AddNpgSql(connectionString, name: "postgresql");

    builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory());
    builder.Host.ConfigureContainer<ContainerBuilder>(containerBuilder =>
    {
        containerBuilder.AddOrderingModules();
    });
    #endregion Configuration

    var app = builder.Build();

    // Outermost, so the request log has the status the exception handler wrote.
    app.UseOrderingRequestLogging();
    // Then the exception handler, so it also catches exceptions from everything below; status code pages turn bare 404/405 into problems.
    app.UseExceptionHandler();
    app.UseStatusCodePages();
    app.UseRouting();
    app.UseMiddleware<RequestBodySizeLimitMiddleware>();   // needs the endpoint, so after routing

    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
    }

    var applyMigrations = builder.Configuration.GetSection("DatabaseOptions").GetValue<bool>("ApplyMigrationsOnStartup");

    if (applyMigrations)
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    app.MapHealthChecks("/health");
    app.MapOrdersEndpoints();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)   // WebApplicationFactory stops the host with HostAbortedException
{
    Log.Fatal(ex, "Ordering.WebApi terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

// Exposed for WebApplicationFactory<Program> in Ordering.WebApi.Tests.
public partial class Program;
