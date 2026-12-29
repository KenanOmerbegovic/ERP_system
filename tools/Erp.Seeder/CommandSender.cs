using Erp.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Seeder;

/// <summary>Sends Application commands, each in its own scope like an HTTP request. A refused command stops the run.</summary>
internal sealed class CommandSender(IServiceProvider services)
{
    public async Task<T> SendAsync<THandler, T>(
        Func<THandler, CancellationToken, Task<Result<T>>> send,
        string step,
        CancellationToken cancellationToken)
        where THandler : notnull
    {
        ArgumentNullException.ThrowIfNull(send);
        await using var scope = services.CreateAsyncScope();
        var result = await send(scope.ServiceProvider.GetRequiredService<THandler>(), cancellationToken);
        return result.IsSuccess ? result.Value : throw new SeedFailedException($"{step} failed: {Describe(result.Error)}");
    }

    public async Task SendAsync<THandler>(
        Func<THandler, CancellationToken, Task<Result>> send,
        string step,
        CancellationToken cancellationToken)
        where THandler : notnull
    {
        ArgumentNullException.ThrowIfNull(send);
        await using var scope = services.CreateAsyncScope();
        var result = await send(scope.ServiceProvider.GetRequiredService<THandler>(), cancellationToken);
        if (result.IsFailure)
        {
            throw new SeedFailedException($"{step} failed: {Describe(result.Error)}");
        }
    }

    internal static string Describe(Error error) => error is ValidationError validation
        ? string.Join("; ", validation.Errors.Select(field => $"{field.Key}: {string.Join(", ", field.Value)}"))
        : $"{error.Code} ({error.Message})";
}
