using System.Diagnostics;
using Erp.Messaging.Outbox;
using Erp.Modules.Core.Infrastructure;
using Erp.Modules.Purchasing.Infrastructure;
using Erp.Modules.Sales.Infrastructure;
using Erp.Modules.Warehouse.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Seeder.Simulation;

/// <summary>Waits until every module has delivered all its integration events. The outbox processors do the work.</summary>
internal static class OutboxDrain
{
    /// <summary>Without any delivery for this long (real time), the processors are stuck.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Returns what is left undelivered; empty when every outbox is empty.</summary>
    public static async Task<IReadOnlyList<string>> WaitAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var sinceProgress = Stopwatch.StartNew();
        var before = int.MaxValue;
        while (true)
        {
            var pending = await PendingAsync(services, cancellationToken);
            var count = pending.Values.Sum();
            if (count == 0)
            {
                return [];
            }

            if (count < before)
            {
                before = count;
                sinceProgress.Restart();
            }
            else if (sinceProgress.Elapsed > Patience)
            {
                return Describe(pending);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
        }
    }

    public static async Task<IReadOnlyList<string>> CheckAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        Describe(await PendingAsync(services, cancellationToken));

    private static List<string> Describe(Dictionary<string, int> pending) =>
        pending.Where(outbox => outbox.Value > 0).Select(outbox => $"Outbox: {outbox.Value} event(s) of {outbox.Key} were not delivered.").ToList();

    private static async Task<Dictionary<string, int>> PendingAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        async Task<int> CountAsync<TDbContext>()
            where TDbContext : DbContext =>
            await scope.ServiceProvider.GetRequiredService<TDbContext>().Set<OutboxMessage>().CountAsync(message => message.ProcessedAt == null, cancellationToken);

        return new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Core"] = await CountAsync<CoreDbContext>(),
            ["Warehouse"] = await CountAsync<WarehouseDbContext>(),
            ["Purchasing"] = await CountAsync<PurchasingDbContext>(),
            ["Sales"] = await CountAsync<SalesDbContext>(),
        };
    }
}
