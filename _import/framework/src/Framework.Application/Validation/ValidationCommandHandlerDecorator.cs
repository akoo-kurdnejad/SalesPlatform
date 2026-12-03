using FluentValidation;
using Framework.Application.Commands;

namespace Framework.Application.Validation;

/// <summary>
/// Validates a command with all registered <see cref="IValidator{T}"/> instances before
/// passing it to the inner handler. Throws <see cref="ValidationException"/> on failure,
/// so the handler never sees an invalid command.
/// </summary>
public sealed class ValidationCommandHandlerDecorator<TCommand> : ICommandHandler<TCommand>
    where TCommand : ICommand
{
    private readonly ICommandHandler<TCommand> _inner;
    private readonly IEnumerable<IValidator<TCommand>> _validators;

    public ValidationCommandHandlerDecorator(ICommandHandler<TCommand> inner, IEnumerable<IValidator<TCommand>> validators)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _validators = validators ?? throw new ArgumentNullException(nameof(validators));
    }

    public async Task HandleAsync(TCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await CommandValidator.ValidateAsync(_validators, command, cancellationToken).ConfigureAwait(false);
        await _inner.HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }
}

/// <inheritdoc cref="ValidationCommandHandlerDecorator{TCommand}"/>
public sealed class ValidationCommandHandlerDecorator<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private readonly ICommandHandler<TCommand, TResult> _inner;
    private readonly IEnumerable<IValidator<TCommand>> _validators;

    public ValidationCommandHandlerDecorator(ICommandHandler<TCommand, TResult> inner, IEnumerable<IValidator<TCommand>> validators)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _validators = validators ?? throw new ArgumentNullException(nameof(validators));
    }

    public async Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await CommandValidator.ValidateAsync(_validators, command, cancellationToken).ConfigureAwait(false);
        return await _inner.HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }
}
