using Erp.Seeder.Simulation;

namespace Erp.Seeder.Tests.Simulation;

public sealed class SimulationOptionsTests
{
    private static readonly DateOnly Today = new(2026, 3, 1);

    [Fact]
    public void Reads_year_seed_scale_and_reset()
    {
        var (options, error) = Parse("--year", "2025", "--seed", "7", "--scale", "full", "--password", "pw", "--reset", "--output", "x.json");

        Assert.Null(error);
        Assert.Equal(new SimulationOptions(2025, 7, SeedSize.Full, "pw", Reset: true, "x.json"), options);
    }

    [Fact]
    public void Seed_scale_and_output_have_defaults()
    {
        var (options, _) = Parse("--year", "2025", "--password", "pw");

        Assert.Equal(new SimulationOptions(2025, 42, SeedSize.Small, "pw", Reset: false, SimulationOptions.DefaultOutputPath), options);
    }

    [Theory]
    [InlineData("2026")] // not over yet
    [InlineData("2027")]
    [InlineData("2006")] // no PDV rate before
    [InlineData("last")]
    public void Refuses_a_year_that_cannot_be_simulated(string year) => Assert.Null(Parse("--year", year, "--password", "pw").Options);

    [Fact]
    public void Needs_a_year_and_a_password()
    {
        Assert.Contains("--year", Parse("--password", "pw").Error, StringComparison.Ordinal);
        Assert.Contains("password", Parse("--year", "2025").Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Takes_the_password_from_the_environment_unless_the_command_line_has_one()
    {
        Assert.Equal("env", SimulationOptions.Parse(["--year", "2025"], "env", Today).Options?.Password);
        Assert.Equal("pw", SimulationOptions.Parse(["--year", "2025", "--password", "pw"], "env", Today).Options?.Password);
        Assert.Null(SimulationOptions.Parse(["--year", "2025"], string.Empty, Today).Options);
    }

    [Theory]
    [InlineData("--scale", "huge")]
    [InlineData("--seed", "-1")]
    [InlineData("--size", "small")]
    [InlineData("--seed")]
    public void Refuses_what_it_does_not_know(params string[] arguments) =>
        Assert.Null(Parse(["--year", "2025", "--password", "pw", .. arguments]).Options);

    private static (SimulationOptions? Options, string? Error) Parse(params string[] arguments) => SimulationOptions.Parse(arguments, null, Today);
}
