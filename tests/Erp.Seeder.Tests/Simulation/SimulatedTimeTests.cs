using Erp.Seeder.Simulation;

namespace Erp.Seeder.Tests.Simulation;

public sealed class SimulatedTimeTests
{
    private static readonly DateOnly Friday = new(2025, 3, 28);

    [Fact]
    public void Every_reading_is_later_than_the_one_before()
    {
        var clock = new SimulatedClock(Friday);
        var readings = Enumerable.Range(0, 100).Select(_ => clock.UtcNow).ToList();

        Assert.Equal(readings.Distinct().Order(), readings);
        Assert.Equal(Friday, clock.Today);
    }

    [Fact]
    public void Moves_forward_only()
    {
        var clock = new SimulatedClock(Friday);
        clock.MoveTo(Friday.AddDays(1));

        Assert.Equal(Friday.AddDays(1), clock.Today);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.MoveTo(Friday));
    }

    [Fact]
    public async Task Scheduled_work_runs_in_order_skips_sundays_and_stops_at_year_end()
    {
        var schedule = new Schedule(new DateOnly(2025, 12, 31));
        var done = new List<string>();
        void On(DateOnly date, string name) => schedule.On(date, _ =>
        {
            done.Add(name);
            return Task.CompletedTask;
        });

        On(Friday.AddDays(2), "sunday");
        On(Friday.AddDays(1), "saturday");
        On(Friday.AddDays(3), "monday");
        On(new DateOnly(2026, 1, 1), "next year");

        await schedule.RunDueAsync(Friday.AddDays(2), CancellationToken.None);
        Assert.Equal(["saturday"], done);

        await schedule.RunDueAsync(new DateOnly(2026, 1, 31), CancellationToken.None);
        Assert.Equal(["saturday", "sunday", "monday"], done);
    }

    [Fact]
    public void Every_nth_occasion_is_due_and_a_postponed_one_comes_next()
    {
        var every = new Every(3, firstAt: 1);
        Assert.Equal([false, true, false, false, true], Enumerable.Range(0, 5).Select(_ => every.Next()));

        every.Postpone();
        Assert.True(every.Next());
        Assert.Equal([false, true], Enumerable.Range(0, 2).Select(_ => every.Next()));
    }
}
