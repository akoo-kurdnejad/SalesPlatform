using FluentValidation;
using FluentValidation.Results;

namespace Framework.Application.Validation;

internal static class CommandValidator
{
    /// <summary>
    /// Runs every validator for <typeparamref name="TCommand"/> and throws one
    /// <see cref="ValidationException"/> carrying all failures, if any.
    /// </summary>
    public static async Task ValidateAsync<TCommand>(
        IEnumerable<IValidator<TCommand>> validators,
        TCommand command,
        CancellationToken cancellationToken)
    {
        var failures = new List<ValidationFailure>();

        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(command, cancellationToken).ConfigureAwait(false);
            failures.AddRange(result.Errors);
        }

        if (failures.Count > 0)
        {
            throw new ValidationException(failures);
        }
    }
}
