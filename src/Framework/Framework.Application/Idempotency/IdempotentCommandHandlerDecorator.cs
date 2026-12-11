using Framework.Application.Commands;

namespace Framework.Application.Idempotency;

/// <summary>
/// Makes an <see cref="IIdempotentCommand"/> safe to repeat (ADR-0013). Runs inside the validation decorator, so an
/// invalid command never consumes a key:
/// <list type="number">
/// <item>a committed record with the same fingerprint returns its id without running the handler (replay);</item>
/// <item>a committed record with a different fingerprint throws <see cref="IdempotencyKeyReusedException"/>;</item>
/// <item>otherwise the record is registered in <see cref="IdempotencyContext"/>, and the service's unit of work saves
/// it in the same transaction as the aggregate the handler creates;</item>
/// <item>if a concurrent request committed the same key first (<see cref="IdempotencyKeyConflictException"/>), the
/// committed record is read in a fresh unit of work and handled as in 1 or 2.</item>
/// </list>
/// </summary>
/// <remarks>Only commands that return the created aggregate's <see cref="Guid"/> are supported.</remarks>
public sealed class IdempotentCommandHandlerDecorator<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>, IIdempotentCommand
{
    private readonly ICommandHandler<TCommand, TResult> _inner;
    private readonly IIdempotencyStore _store;
    private readonly IdempotencyContext _context;

    public IdempotentCommandHandlerDecorator(ICommandHandler<TCommand, TResult> inner, IIdempotencyStore store, IdempotencyContext context)
    {
        if (typeof(TResult) != typeof(Guid))
        {
            throw new InvalidOperationException(
                $"Idempotent command '{typeof(TCommand).Name}' must return the created aggregate's Guid id, not '{typeof(TResult).Name}'.");
        }

        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var scope = command.IdempotencyScope;
        var key = command.IdempotencyKey;
        var fingerprint = IdempotencyFingerprint.Compute(command);

        var existing = await _store.FindAsync(scope, key, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return Replay(existing, fingerprint, scope, key);

        _context.Begin(scope, key, fingerprint);
        try
        {
            return await _inner.HandleAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (IdempotencyKeyConflictException)
        {
            // A concurrent request with the same key committed first; this request's transaction was rolled back.
            var committed = await _store.FindCommittedAsync(scope, key, cancellationToken).ConfigureAwait(false);
            if (committed is null)
                throw;

            return Replay(committed, fingerprint, scope, key);
        }
    }

    private TResult Replay(IdempotencyEntry entry, string fingerprint, Guid scope, string key)
    {
        if (!string.Equals(entry.Fingerprint, fingerprint, StringComparison.Ordinal))
            throw new IdempotencyKeyReusedException(scope, key);

        _context.MarkReplayed();
        return (TResult)(object)entry.ResultId;
    }
}
