using System.Globalization;

namespace Erp.Seeder.Simulation;

/// <summary>How much trading one simulated year holds. A deal is an offer or an order; most become deliveries and invoices.</summary>
internal sealed record SimulationProfile(SeedProfile MasterData, int Deals);

/// <summary>The command line of <c>simulate</c>. As for seeding, there is no default password.</summary>
internal sealed record SimulationOptions(int Year, int Seed, SeedSize Scale, string Password, bool Reset, string OutputPath)
{
    public const string Command = "simulate";

    /// <summary>The seeded PDV rates start in 2006, when PDV was introduced.</summary>
    public const int FirstYear = 2007;

    public static readonly string DefaultOutputPath = Path.Combine("artifacts", "seed", "expected-answers.json");

    public static readonly string Usage =
        "Usage: Erp.Seeder simulate --year <year> [--seed <number>] [--scale small|full] [--password <password>] [--reset] [--output <file>]\n" +
        "  --year      The year to simulate; it must be over.\n" +
        "  --seed      The same year, seed and scale give the same data (default 42).\n" +
        $"  --password  Password for every seeded user. Not needed if {SeedOptions.PasswordVariable} is set; wins over it if both are given.\n" +
        "  --reset     Drop and re-create all module schemas first. Deletes all data in them; only for local " +
        $"{DevelopmentDatabase.DevelopmentName} and {DevelopmentDatabase.TestNamePrefix}* databases.\n" +
        $"  --output    Where the expected answers are written (default {DefaultOutputPath}).";

    public string ScaleName => Scale == SeedSize.Small ? "small" : "full";

    public SimulationProfile Profile => Scale switch
    {
        SeedSize.Small => new SimulationProfile(new SeedProfile(BusinessPartners: 25, Articles: 40, Warehouses: 2, PurchaseOrders: 0, SalesOrders: 0), Deals: 180),
        SeedSize.Full => new SimulationProfile(new SeedProfile(BusinessPartners: 500, Articles: 2000, Warehouses: 4, PurchaseOrders: 0, SalesOrders: 0), Deals: 3500),
        _ => throw new InvalidOperationException($"Unknown scale {Scale}."),
    };

    /// <param name="args">The arguments after <see cref="Command"/>.</param>
    /// <param name="today">The real date: a year that is not over cannot be simulated, its documents would lie in the future.</param>
    public static (SimulationOptions? Options, string? Error) Parse(IReadOnlyList<string> args, string? passwordFromEnvironment, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(args);

        int? year = null;
        var seed = 42;
        var scale = SeedSize.Small;
        var password = passwordFromEnvironment;
        var reset = false;
        var output = DefaultOutputPath;
        for (var index = 0; index < args.Count; index++)
        {
            var name = args[index];
            if (name == "--reset")
            {
                reset = true;
                continue;
            }

            if (index + 1 >= args.Count)
            {
                return (null, $"Unknown or incomplete argument '{name}'.");
            }

            var value = args[++index];
            switch (name)
            {
                case "--year" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedYear):
                    year = parsedYear;
                    break;
                case "--seed" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedSeed):
                    seed = parsedSeed;
                    break;
                case "--scale" when value is "small" or "full":
                    scale = value == "small" ? SeedSize.Small : SeedSize.Full;
                    break;
                case "--password":
                    password = value;
                    break;
                case "--output" when !string.IsNullOrWhiteSpace(value):
                    output = value;
                    break;
                default:
                    return (null, $"Unknown argument or value: '{name} {(name == "--password" ? "…" : value)}'.");
            }
        }

        if (year is null)
        {
            return (null, "Say which year to simulate with --year.");
        }

        if (year < FirstYear || year >= today.Year)
        {
            return (null, $"The year must be over and not before {FirstYear}; {year} cannot be simulated.");
        }

        return string.IsNullOrEmpty(password)
            ? (null, $"A password is required: pass --password or set {SeedOptions.PasswordVariable}.")
            : (new SimulationOptions(year.Value, seed, scale, password, reset, output), null);
    }
}
