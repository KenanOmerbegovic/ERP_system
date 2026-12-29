using Erp.SharedKernel.Time;

namespace Erp.Seeder.Simulation;

/// <summary>
/// The time the modules see while a year is simulated: the simulator moves it from business day to business day, never
/// back. Every read is a millisecond later than the one before, because outbox messages and stock movements are ordered
/// by time and must never tie. Safe to read from the outbox processors' threads.
/// </summary>
internal sealed class SimulatedClock(DateOnly start) : IClock
{
    /// <summary>08:00 UTC is the same calendar day in Sarajevo, summer and winter.</summary>
    private static readonly TimeOnly OpeningTime = new(8, 0);

    private readonly Lock _lock = new();
    private DateTimeOffset _now = At(start);

    public DateTimeOffset UtcNow
    {
        get
        {
            lock (_lock)
            {
                _now = _now.AddMilliseconds(1);
                return _now;
            }
        }
    }

    public DateOnly Today
    {
        get
        {
            lock (_lock)
            {
                return DateOnly.FromDateTime(_now.UtcDateTime);
            }
        }
    }

    public void MoveTo(DateOnly date)
    {
        lock (_lock)
        {
            var today = DateOnly.FromDateTime(_now.UtcDateTime);
            if (date < today)
            {
                throw new ArgumentOutOfRangeException(nameof(date), date, $"The simulated time is already {today:yyyy-MM-dd}.");
            }

            if (date > today)
            {
                _now = At(date);
            }
        }
    }

    private static DateTimeOffset At(DateOnly date) => new(date.ToDateTime(OpeningTime), TimeSpan.Zero);
}
