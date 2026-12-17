using FluentValidation;
using Framework.Application.Queries;

namespace Framework.Application.Validation;

/// <summary>
/// Validates a query with all registered <see cref="IValidator{T}"/> instances before
/// passing it to the inner handler. Throws <see cref="ValidationException"/> on failure,
/// so the handler never sees an invalid query.
/// </summary>
public sealed class ValidationQueryHandlerDecorator<TQuery, TResult> : IQueryHandler<TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    private readonly IQueryHandler<TQuery, TResult> _inner;
    private readonly IEnumerable<IValidator<TQuery>> _validators;

    public ValidationQueryHandlerDecorator(IQueryHandler<TQuery, TResult> inner, IEnumerable<IValidator<TQuery>> validators)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _validators = validators ?? throw new ArgumentNullException(nameof(validators));
    }

    public async Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await CommandValidator.ValidateAsync(_validators, query, cancellationToken).ConfigureAwait(false);
        return await _inner.HandleAsync(query, cancellationToken).ConfigureAwait(false);
    }
}
