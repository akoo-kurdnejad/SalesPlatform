using System.Collections.Concurrent;
using Autofac;
using FluentValidation;
using FluentValidation.Results;
using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Framework.Domain.Rules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Ordering.ApplicationService.Exceptions;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Exception;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// The real host (middleware, endpoint, exception handlers, OpenAPI) with one test double: <see cref="ICommandBus"/>
/// is replaced by <see cref="ScriptedCommandBus"/>, which reacts to the Idempotency-Key header. No database is used.
/// Log entries are captured so tests can check what the server logged for a response.
/// </summary>
public sealed class ApiTestFactory : WebApplicationFactory<Program>
{
    public static readonly Guid PlacedOrderId = Guid.Parse("3f1c2b9e-6a1d-4c39-9f1e-2d7a5b8c0e11");

    /// <summary>Values carried by the not-found and version-mismatch exceptions, to prove that they never reach a response.</summary>
    public static readonly Guid FailedOrderId = Guid.Parse("a4d0e7c3-58b1-4f6e-8c27-91f3b6d20e5a");
    public const long ExpectedVersion = 734_159_026_481;
    public const long ActualVersion = 918_203_746_550;

    public CapturingLoggerProvider Logs { get; } = new();

    public ConcurrentQueue<object> DispatchedCommands { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");   // no user-secrets, no startup migrations
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Autofac modules register the real bus; a later registration wins. ConfigureTestContainer is not applied
        // with minimal hosting, so the override goes here.
        builder.ConfigureContainer<ContainerBuilder>(container =>
        {
            container.RegisterInstance(DispatchedCommands);
            container.RegisterType<ScriptedCommandBus>().As<ICommandBus>().InstancePerLifetimeScope();
        });
        return base.CreateHost(builder);
    }

    /// <summary>Idempotency-Key values that make the scripted bus throw, and the exception each one throws.</summary>
    public static readonly IReadOnlyDictionary<string, Func<Exception>> Failures = new Dictionary<string, Func<Exception>>
    {
        ["validation"] = () => new ValidationException(
        [
            new ValidationFailure("Items[1].Quantity", "تعداد باید بزرگ‌تر از صفر باشد."),
            new ValidationFailure("ShippingAddress.City", "شهر الزامی است."),
            new ValidationFailure("Idempotency-Key", "کلید یکتای درخواست (Idempotency-Key) الزامی است.")
        ]),
        ["business-rule"] = () => new BusinessRuleValidationException(new BrokenRule("Order items must share one currency.")),
        ["domain"] = () => new OrderingDomainException("Order cannot contain the same product variant more than once."),
        ["reused"] = () => new IdempotencyKeyReusedException(Guid.NewGuid(), "reused"),
        ["concurrency"] = () => new DbUpdateConcurrencyException("The order was changed by another request."),
        ["not-found"] = () => new OrderNotFoundException(FailedOrderId),
        ["version-mismatch"] = () => new OrderVersionMismatchException(FailedOrderId, ExpectedVersion, ActualVersion),
        ["unsupported"] = () => new UnsupportedOrderStatusException(OrderStatus.StockReserved),
        ["unexpected"] = () => new InvalidOperationException(
            "Npgsql failed on table \"Ordering\".\"Orders\" with Password=secret")
    };

    private sealed class BrokenRule(string message) : IBusinessRule
    {
        public string Message => message;

        public bool IsBroken() => true;
    }

    /// <summary>
    /// "replay" marks the request as replayed; a key from <see cref="Failures"/> throws; anything else succeeds.
    /// </summary>
    private sealed class ScriptedCommandBus(IdempotencyContext idempotencyContext, ConcurrentQueue<object> dispatched) : ICommandBus
    {
        public Task DispatchAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default)
            where TCommand : ICommand =>
            throw new NotSupportedException();

        public Task<TResult> DispatchAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default)
            where TCommand : ICommand<TResult>
        {
            dispatched.Enqueue(command!);
            var key = command is IIdempotentCommand idempotent ? idempotent.IdempotencyKey : null;

            if (key is not null && Failures.TryGetValue(key, out var failure))
                throw failure();

            if (key == "replay")
                idempotencyContext.MarkReplayed();

            return Task.FromResult((TResult)(object)PlacedOrderId);
        }
    }
}

/// <summary>Keeps every log entry written through the host's logging pipeline.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<(LogLevel Level, string Category, string Message, Exception? Exception)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Entries);

    public void Dispose()
    {
    }

    private sealed class Logger(
        string category,
        ConcurrentQueue<(LogLevel Level, string Category, string Message, Exception? Exception)> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            entries.Enqueue((logLevel, category, formatter(state, exception), exception));
    }
}
