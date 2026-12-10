using Framework.Application.Commands;
using Framework.Application.Idempotency;

namespace Framework.Application.Tests.Idempotency;

public class IdempotentCommandHandlerDecoratorTests
{
    private sealed record SampleCommand(string IdempotencyKey, Guid IdempotencyScope, int Quantity)
        : ICommand<Guid>, IIdempotentCommand;

    private sealed record CountCommand(string IdempotencyKey, Guid IdempotencyScope)
        : ICommand<int>, IIdempotentCommand;

    private sealed class FakeStore : IIdempotencyStore
    {
        public IdempotencyEntry? Current { get; set; }
        public IdempotencyEntry? Committed { get; set; }
        public int FindCalls { get; private set; }
        public int FindCommittedCalls { get; private set; }

        public Task<IdempotencyEntry?> FindAsync(Guid scope, string key, CancellationToken cancellationToken = default)
        {
            FindCalls++;
            return Task.FromResult(Current);
        }

        public Task<IdempotencyEntry?> FindCommittedAsync(Guid scope, string key, CancellationToken cancellationToken = default)
        {
            FindCommittedCalls++;
            return Task.FromResult(Committed);
        }
    }

    private sealed class CountingHandler(IdempotencyContext context) : ICommandHandler<SampleCommand, Guid>
    {
        public static readonly Guid CreatedId = Guid.NewGuid();
        public int Calls { get; private set; }
        public PendingIdempotencyRecord? PendingSeenByHandler { get; private set; }
        public Exception? Throw { get; set; }

        public Task<Guid> HandleAsync(SampleCommand command, CancellationToken cancellationToken = default)
        {
            Calls++;
            PendingSeenByHandler = context.Pending;
            return Throw is null ? Task.FromResult(CreatedId) : Task.FromException<Guid>(Throw);
        }
    }

    private static readonly SampleCommand Command = new("key-1", Guid.NewGuid(), 2);

    private readonly FakeStore _store = new();
    private readonly IdempotencyContext _context = new();
    private readonly CountingHandler _handler;
    private readonly IdempotentCommandHandlerDecorator<SampleCommand, Guid> _decorator;

    public IdempotentCommandHandlerDecoratorTests()
    {
        _handler = new CountingHandler(_context);
        _decorator = new IdempotentCommandHandlerDecorator<SampleCommand, Guid>(_handler, _store, _context);
    }

    private static string FingerprintOf(SampleCommand command) => IdempotencyFingerprint.Compute(command);

    [Fact]
    public async Task First_request_registers_the_pending_record_and_runs_the_handler_once()
    {
        var id = await _decorator.HandleAsync(Command);

        Assert.Equal(CountingHandler.CreatedId, id);
        Assert.Equal(1, _handler.Calls);
        Assert.Equal(new PendingIdempotencyRecord(Command.IdempotencyScope, Command.IdempotencyKey, FingerprintOf(Command)),
            _handler.PendingSeenByHandler);
        Assert.False(_context.WasReplayed);
    }

    [Fact]
    public async Task Repeat_with_the_same_content_returns_the_stored_id_without_running_the_handler()
    {
        var storedId = Guid.NewGuid();
        _store.Current = new IdempotencyEntry(FingerprintOf(Command), storedId);

        var id = await _decorator.HandleAsync(Command);

        Assert.Equal(storedId, id);
        Assert.Equal(0, _handler.Calls);
        Assert.True(_context.WasReplayed);
        Assert.Null(_context.Pending);
    }

    [Fact]
    public async Task Repeat_with_different_content_is_rejected_without_running_the_handler()
    {
        _store.Current = new IdempotencyEntry(FingerprintOf(Command with { Quantity = 99 }), Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<IdempotencyKeyReusedException>(() => _decorator.HandleAsync(Command));

        Assert.Equal(Command.IdempotencyScope, ex.Scope);
        Assert.Equal(Command.IdempotencyKey, ex.Key);
        Assert.Equal(0, _handler.Calls);
        Assert.False(_context.WasReplayed);
    }

    [Fact]
    public async Task Concurrent_commit_with_the_same_content_is_replayed_from_the_committed_record()
    {
        var committedId = Guid.NewGuid();
        _handler.Throw = new IdempotencyKeyConflictException();
        _store.Committed = new IdempotencyEntry(FingerprintOf(Command), committedId);

        var id = await _decorator.HandleAsync(Command);

        Assert.Equal(committedId, id);
        Assert.Equal(1, _store.FindCommittedCalls);
        Assert.True(_context.WasReplayed);
        Assert.Null(_context.Pending);
    }

    [Fact]
    public async Task Concurrent_commit_with_different_content_is_rejected()
    {
        _handler.Throw = new IdempotencyKeyConflictException();
        _store.Committed = new IdempotencyEntry(FingerprintOf(Command with { Quantity = 99 }), Guid.NewGuid());

        await Assert.ThrowsAsync<IdempotencyKeyReusedException>(() => _decorator.HandleAsync(Command));
        Assert.False(_context.WasReplayed);
    }

    [Fact]
    public async Task Conflict_without_a_committed_record_rethrows_the_original_exception()
    {
        var conflict = new IdempotencyKeyConflictException();
        _handler.Throw = conflict;
        _store.Committed = null;

        var thrown = await Assert.ThrowsAsync<IdempotencyKeyConflictException>(() => _decorator.HandleAsync(Command));

        Assert.Same(conflict, thrown);
    }

    [Fact]
    public async Task Other_handler_failures_propagate_without_reading_the_committed_record()
    {
        _handler.Throw = new InvalidOperationException("boom");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _decorator.HandleAsync(Command));

        Assert.Equal(0, _store.FindCommittedCalls);
    }

    [Fact]
    public async Task Null_command_is_rejected() =>
        await Assert.ThrowsAsync<ArgumentNullException>(() => _decorator.HandleAsync(null!));

    [Fact]
    public void Idempotent_command_with_a_result_other_than_Guid_is_rejected_at_construction() =>
        Assert.Throws<InvalidOperationException>(() =>
            new IdempotentCommandHandlerDecorator<CountCommand, int>(new IntHandler(), _store, _context));

    private sealed class IntHandler : ICommandHandler<CountCommand, int>
    {
        public Task<int> HandleAsync(CountCommand command, CancellationToken cancellationToken = default) => Task.FromResult(1);
    }
}

public class IdempotencyContextTests
{
    [Fact]
    public void New_context_has_no_pending_record_and_is_not_replayed()
    {
        var context = new IdempotencyContext();

        Assert.Null(context.Pending);
        Assert.False(context.WasReplayed);
    }

    [Fact]
    public void Begin_sets_the_pending_record()
    {
        var context = new IdempotencyContext();
        var scope = Guid.NewGuid();

        context.Begin(scope, "key-1", "v1:abc");

        Assert.Equal(new PendingIdempotencyRecord(scope, "key-1", "v1:abc"), context.Pending);
    }

    [Fact]
    public void Begin_twice_in_one_scope_is_rejected()
    {
        var context = new IdempotencyContext();
        context.Begin(Guid.NewGuid(), "key-1", "v1:abc");

        Assert.Throws<InvalidOperationException>(() => context.Begin(Guid.NewGuid(), "key-2", "v1:def"));
    }

    [Fact]
    public void MarkReplayed_clears_the_pending_record()
    {
        var context = new IdempotencyContext();
        context.Begin(Guid.NewGuid(), "key-1", "v1:abc");

        context.MarkReplayed();

        Assert.True(context.WasReplayed);
        Assert.Null(context.Pending);
    }
}
