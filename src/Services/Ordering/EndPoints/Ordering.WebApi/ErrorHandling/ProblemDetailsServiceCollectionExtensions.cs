using Microsoft.AspNetCore.Routing;

namespace Ordering.WebApi.ErrorHandling;

internal static class ProblemDetailsServiceCollectionExtensions
{
    /// <summary>
    /// ADR-0017: problem+json for every error, a traceId on every problem (including 404/405 from status code pages),
    /// and the exception handlers in the order they are asked. The catch-all 500 handler is last.
    /// </summary>
    public static IServiceCollection AddOrderingProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions["traceId"] = ProblemResponses.TraceId(context.HttpContext));

        services.AddExceptionHandler<ValidationExceptionHandler>();
        services.AddExceptionHandler<BadRequestExceptionHandler>();
        services.AddExceptionHandler<IdempotencyKeyReusedExceptionHandler>();
        services.AddExceptionHandler<DomainExceptionHandler>();
        services.AddExceptionHandler<ConcurrencyExceptionHandler>();
        services.AddExceptionHandler<OrderNotFoundExceptionHandler>();
        services.AddExceptionHandler<OrderVersionMismatchExceptionHandler>();
        services.AddExceptionHandler<UnhandledExceptionHandler>();

        // Unreadable bodies throw BadHttpRequestException in every environment (the default is Development only),
        // so they reach BadRequestExceptionHandler instead of ending as an empty 400.
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

        return services;
    }
}
