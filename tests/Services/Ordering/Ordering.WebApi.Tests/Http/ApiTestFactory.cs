using System.Collections.Concurrent;
using System.Diagnostics;
using Autofac;
using FluentValidation;
using FluentValidation.Results;
using Framework.Application.Commands;
using Framework.Application.Idempotency;
using Framework.Application.Queries;
using Framework.Domain.Rules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ordering.ApplicationService.DTOs.Orders;
using Ordering.ApplicationService.Exceptions;
using Ordering.ApplicationService.Features.Orders.Commands;
using Ordering.Domain.Models.Orders.Enums;
using Ordering.Domain.Models.Orders.Exception;
using Ordering.WebApi.Tests.Observability;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog.Core;
using OrderingDomainException = Ordering.Domain.Models.Orders.Exception.DomainException;

namespace Ordering.WebApi.Tests.Http;

/// <summary>
/// The real host (middleware, endpoint, exception handlers, OpenAPI) with two test doubles: <see cref="ICommandBus"/>
/// is replaced by <see cref="ScriptedCommandBus"/>, which reacts to the Idempotency-Key header, and <see cref="IQueryBus"/>
/// by <see cref="ScriptedQueryBus"/>, which answers every query with a fixed result. No database is used.
/// Log entries are captured so tests can check what the server logged for a response.
/// </summary>
public sealed class ApiTestFactory : WebApplicationFactory<Program>
{
    public static readonly Guid PlacedOrderId = Guid.Parse("3f1c2b9e-6a1d-4c39-9f1e-2d7a5b8c0e11");

    /// <summary>Values carried by the not-found and version-mismatch exceptions, to prove that they never reach a response.</summary>
    public static readonly Guid FailedOrderId = Guid.Parse("a4d0e7c3-58b1-4f6e-8c27-91f3b6d20e5a");
    public const long ExpectedVersion = 734_159_026_481;
    public const long ActualVersion = 918_203_746_550;

    /// <summary>Every Serilog event of the host.</summary>
    public CapturingLogSink Logs { get; } = new();

    /// <summary>Every span the host ended, from all instrumented sources (in-memory exporter, no collector).</summary>
    public ConcurrentCollection<Activity> Spans { get; } = new();

    /// <summary>Metric snapshots; call <see cref="FlushMetrics"/> first.</summary>
    public ConcurrentCollection<MetricSnapshot> Metrics { get; } = new();

    /// <summary>Collects and exports the current metric values into <see cref="Metrics"/>.</summary>
    public void FlushMetrics() => Assert.True(Services.GetRequiredService<MeterProvider>().ForceFlush(10_000));

    public ConcurrentQueue<object> DispatchedCommands { get; } = new();

    public ConcurrentQueue<object> DispatchedQueries { get; } = new();

    /// <summary>The answer to every query for one order, with a different value in every field.</summary>
    public static readonly OrderDetailsDTO StoredOrder = new(
        PlacedOrderId,
        Guid.Parse("7d1f3a52-2c4e-4b8a-9d36-0f5e1c2b3a4d"),
        "Cancelled",
        new DateTimeOffset(2026, 12, 17, 8, 30, 15, TimeSpan.Zero),
        2801m,
        "IRR",
        new OrderAddressDTO("Iran", "", "Tehran", "Valiasr St.", "1234567890"),
        new OrderAddressDTO("Turkey", "Marmara", "Istanbul", "Istiklal Cd.", "34430"),
        [
            new OrderDetailsItemDTO(
                Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222222"),
                "Keyboard", 1250.50m, "IRR", 2, 2501m),
            new OrderDetailsItemDTO(
                Guid.Parse("33333333-3333-3333-3333-333333333333"), Guid.Parse("44444444-4444-4444-4444-444444444444"),
                "Mouse", 100m, "IRR", 3, 300m)
        ],
        ClosureReason: "Customer changed their mind.",
        Version: 7);

    /// <summary>Version in the result of every cancel or confirm; becomes the ETag of the response.</summary>
    public const long LifecycleVersion = 5;

    /// <summary>The answer to every query for a customer's orders: page 2 of 3 orders, with one order on it.</summary>
    public static readonly OrderSummaryPageDTO StoredPage = new(
        Page: 2,
        PageSize: 2,
        TotalCount: 3,
        [
            new OrderSummaryDTO(
                Guid.Parse("5b2e8c71-0d4f-4a3e-b9c6-7e1f2a3d4c5b"),
                "Cancelled",
                1500.25m,
                "IRR",
                ItemCount: 4,
                new DateTimeOffset(2026, 12, 18, 9, 45, 0, TimeSpan.Zero))
        ]);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");   // no user-secrets, no startup migrations
        builder.UseSetting("Observability:TraceSamplingRatio", "1");   // every trace, also without a sampled caller
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILogEventSink>(Logs);
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans));
            services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddInMemoryExporter(Metrics));
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Autofac modules register the real bus; a later registration wins. ConfigureTestContainer is not applied
        // with minimal hosting, so the override goes here.
        builder.ConfigureContainer<ContainerBuilder>(container =>
        {
            container.RegisterInstance(DispatchedCommands);
            container.RegisterType<ScriptedCommandBus>().As<ICommandBus>().InstancePerLifetimeScope();
            container.RegisterInstance<IQueryBus>(new ScriptedQueryBus(DispatchedQueries));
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
    /// A cancel or confirm succeeds with the order in its target status at <see cref="LifecycleVersion"/>.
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
            if (command is CancelOrderCommand cancel)
                return Task.FromResult((TResult)(object)new OrderLifecycleResultDTO(cancel.OrderId, "Cancelled", LifecycleVersion));
            if (command is ConfirmOrderCommand confirm)
                return Task.FromResult((TResult)(object)new OrderLifecycleResultDTO(confirm.OrderId, "Confirmed", LifecycleVersion));

            var key = command is IIdempotentCommand idempotent ? idempotent.IdempotencyKey : null;

            if (key is not null && Failures.TryGetValue(key, out var failure))
                throw failure();

            if (key == "replay")
                idempotencyContext.MarkReplayed();

            return Task.FromResult((TResult)(object)PlacedOrderId);
        }
    }
}

/// <summary>
/// Records every query and answers it with the fixed result of its type. The real bus is replaced, so validators do not run:
/// what a test sees dispatched is exactly what the endpoint built.
/// </summary>
internal sealed class ScriptedQueryBus(ConcurrentQueue<object> dispatched) : IQueryBus
{
    public Task<TResult> QueryAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default)
        where TQuery : IQuery<TResult>
    {
        dispatched.Enqueue(query!);
        object answer = typeof(TResult) == typeof(OrderDetailsDTO) ? ApiTestFactory.StoredOrder
            : typeof(TResult) == typeof(OrderSummaryPageDTO) ? ApiTestFactory.StoredPage
            : throw new NotSupportedException($"No scripted answer for {typeof(TQuery).Name}.");
        return Task.FromResult((TResult)answer);
    }
}


