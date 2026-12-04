using Autofac;
using Framework.Application.Commands;

namespace Framework.Application.Autofac
{
    public sealed class AutofacCommandBus : ICommandBus
    {
        private readonly IComponentContext _context;

        public AutofacCommandBus(IComponentContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public Task DispatchAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand
        {
            ArgumentNullException.ThrowIfNull(command);
            var handler = _context.Resolve<ICommandHandler<TCommand>>();
            return handler.HandleAsync(command, cancellationToken);
        }

        public Task<TResult> DispatchAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand<TResult>
        {
            ArgumentNullException.ThrowIfNull(command);
            var handler = _context.Resolve<ICommandHandler<TCommand, TResult>>();
            return handler.HandleAsync(command, cancellationToken);
        }
    }
}
