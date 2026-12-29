using Erp.Localization.BiH;
using Erp.Seeder;
using Erp.Seeder.Simulation;
using Erp.SharedKernel.Time;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, press) =>
{
    press.Cancel = true;
    cancellation.Cancel();
};

var password = Environment.GetEnvironmentVariable(SeedOptions.PasswordVariable);
return args is [SimulationOptions.Command, .. var arguments]
    ? await SimulateAsync(arguments, password, cancellation.Token)
    : await SeedAsync(args, password, cancellation.Token);

static async Task<int> SeedAsync(string[] args, string? password, CancellationToken cancellationToken)
{
    var (options, error) = SeedOptions.Parse(args, password);
    if (options is null)
    {
        return await RefuseAsync(error, SeedOptions.Usage + "\n" + SimulationOptions.Usage);
    }

    using var host = SeederHost.Build();
    return await SeedRun.ExecuteAsync(host, options, Console.Out, cancellationToken);
}

static async Task<int> SimulateAsync(string[] args, string? password, CancellationToken cancellationToken)
{
    var (options, error) = SimulationOptions.Parse(args, password, new SystemClock(BiHLocale.TimeZone).Today);
    if (options is null)
    {
        return await RefuseAsync(error, SimulationOptions.Usage);
    }

    var clock = new SimulatedClock(new DateOnly(options.Year, 1, 1));
    using var host = SeederHost.Build(clock: clock);
    return await SimulationRun.ExecuteAsync(host, clock, options, Console.Out, cancellationToken);
}

static async Task<int> RefuseAsync(string? error, string usage)
{
    await Console.Error.WriteLineAsync(error);
    await Console.Error.WriteLineAsync(usage);
    return 2;
}
