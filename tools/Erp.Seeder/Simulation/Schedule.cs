namespace Erp.Seeder.Simulation;

/// <summary>
/// What earlier documents lead to on a later day (a delivery after an order, an invoice after a delivery), in the order
/// it was scheduled. Nothing happens on Sundays: such work moves to Monday. What falls after the year's end is not
/// done, so some orders stay open and some deliveries uninvoiced, as at any real year end.
/// </summary>
internal sealed class Schedule(DateOnly lastDay)
{
    private readonly PriorityQueue<Func<CancellationToken, Task>, (DateOnly Date, int Sequence)> _work = new();
    private int _sequence;

    public static bool IsBusinessDay(DateOnly date) => date.DayOfWeek != DayOfWeek.Sunday;

    public void On(DateOnly date, Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var day = IsBusinessDay(date) ? date : date.AddDays(1);
        if (day <= lastDay)
        {
            _work.Enqueue(work, (day, _sequence++));
        }
    }

    /// <summary>Does everything due by <paramref name="date"/>, including work that work itself schedules for that day.</summary>
    public async Task RunDueAsync(DateOnly date, CancellationToken cancellationToken)
    {
        while (_work.TryPeek(out _, out var due) && due.Date <= date)
        {
            await _work.Dequeue()(cancellationToken);
        }
    }
}
