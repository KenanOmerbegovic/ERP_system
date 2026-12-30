using Erp.Modules.Core.Domain.Articles;
using Erp.Seeder.Data;
using Erp.Seeder.Simulation;

namespace Erp.Seeder.Tests.Simulation;

public sealed class ExpectedAnswersTests
{
    private static readonly SimulationOptions Options = new(2025, 42, SeedSize.Small, "pw", Reset: true, "unused.json");
    private static readonly SeedData Data = TradingYear.Prepare(Options);
    private static readonly DateOnly June = new(2025, 6, 30);
    private static readonly DateOnly July = new(2025, 7, 1);

    [Fact]
    public void PDV_follows_the_rate_valid_on_the_date_and_corrections_keep_the_invoice_rate()
    {
        var tally = new TradingTally(Data.VatRates);
        var (customer, article) = (Data.Partners[0].Code, Data.Articles[0].Code);
        tally.AddRevenue(June, June, customer, article, 100m, sign: 1);
        tally.AddRevenue(July, July, customer, article, 100m, sign: 1);
        tally.AddRevenue(July, June, customer, article, 50m, sign: -1); // a credit note in July on the June invoice

        Assert.Equal([17m, 18m, -8.5m], tally.Facts.Revenue.Select(fact => fact.Vat));
    }

    [Fact]
    public void Adds_up_months_quarters_margins_and_corrections()
    {
        var tally = new TradingTally(Data.VatRates);
        var goods = Data.Articles.First(article => article.Type == ArticleType.Goods);
        var (first, second) = (Data.Partners[0].Code, Data.Partners[1].Code);
        tally.AddRevenue(June, June, first, goods.Code, 100m, sign: 1);
        tally.AddRevenue(July, July, second, goods.Code, 300m, sign: 1);
        tally.AddRevenue(July, June, first, goods.Code, 20m, sign: -1);
        tally.AddCost(June, goods.Code, 250m);
        tally.AddCost(July, goods.Code, -10m);
        tally.AddPurchase(July, July, second, goods.Code, 70m, sign: 1);
        tally.Stock.Receive(Data.Warehouses[1].Code, goods.Code, new GoodsPick(4.50m, null, []), 9m);
        tally.Count(DocumentKinds.Returns);
        tally.Count(DocumentKinds.ReturnStornos);
        tally.Count(DocumentKinds.SalesInvoiceStornos);

        var answers = ExpectedAnswers.From(tally.Facts, Data, Options);

        Assert.Equal(380m, answers.Revenue.Total);
        Assert.Equal([0m, 100m, 280m, 0m], answers.Revenue.ByQuarter.Select(quarter => quarter.Amount));
        Assert.Equal(("2025-07", 280m), (answers.Revenue.ByMonth[6].Period, answers.Revenue.ByMonth[6].Amount));
        Assert.Equal([(1, second, 300m), (2, first, 80m)], answers.TopCustomers.Select(customer => (customer.Rank, customer.Code, customer.Amount)));
        Assert.Equal((second, 70m), Assert.Single(answers.Purchases.BySupplier.Select(supplier => (supplier.Code, supplier.Amount))));
        Assert.Equal([0m, 9m], answers.StockAtYearEnd.Select(warehouse => warehouse.Value));
        var margin = Assert.Single(answers.GrossMarginByArticleGroup);
        Assert.Equal(Data.ArticleGroups.Single(group => group.Name == goods.Group).Code, margin.Code);
        Assert.Equal((goods.Group, 380m, 240m, 140m, 36.84m), (margin.Group, margin.Revenue, margin.Cost, margin.Margin, margin.MarginPercent));
        Assert.Equal((1, 2), (answers.Corrections.Returns, answers.Corrections.Stornos));
        Assert.Contains("\"quantity\": 4.5,", answers.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain("\r", answers.ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_difference_between_tally_and_database_is_reported_with_both_amounts()
    {
        var tally = new TradingTally(Data.VatRates);
        tally.AddRevenue(June, June, "P00001", "A00001", 100m, sign: 1);
        var stored = tally.Facts with { Revenue = [new RevenueFact(June, "P00001", "A00001", 99m, 17m)] };

        var problems = new List<string>();
        SimulationChecks.CompareFacts(tally.Facts, tally.Facts, problems);
        Assert.Empty(problems);

        SimulationChecks.CompareFacts(tally.Facts, stored, problems);
        Assert.Contains("2025-06 P00001 A00001: expected 100 / 17", Assert.Single(problems), StringComparison.Ordinal);
    }

    [Fact]
    public void FR_MD_05_a_different_or_missing_group_margin_is_reported()
    {
        GroupMargin[] expected = [new("ALAT", "Alati", 100m, 60m, 40m, 40m), new("USLUGE", "Usluge", 50m, 0m, 50m, 100m)];
        var problems = new List<string>();
        SimulationChecks.CompareMargins(expected, [.. expected], problems);
        Assert.Empty(problems);

        SimulationChecks.CompareMargins(expected, [expected[0] with { Cost = 61m, Margin = 39m }], problems);
        Assert.Equal(2, problems.Count);
        Assert.Contains("ALAT: expected 'Alati' 100 - 60 = 40, the database has 'Alati' 100 - 61 = 39", problems[0], StringComparison.Ordinal);
        Assert.Contains("USLUGE", problems[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Master_data_is_opened_in_the_simulated_year_with_tracked_articles_and_reserved_domains()
    {
        Assert.All(Data.OpeningReceipts, receipt => Assert.Equal(new DateOnly(2025, 1, 1), receipt.DocumentDate));
        Assert.True(Data.Articles.Count(article => article.Tracking == TrackingType.Lot) >= 3);
        Assert.True(Data.Articles.Count(article => article.Tracking == TrackingType.Serial) >= 3);
        Assert.All(Data.Articles, article => Assert.Contains(Data.ArticleGroups, group => group.Name == article.Group));
        Assert.All(
            Data.OpeningReceipts.SelectMany(receipt => receipt.Lines).GroupBy(line => line.ArticleCode),
            lines => Assert.Single(lines.Select(line => line.UnitCost).Distinct()));
        Assert.All(Data.Roles.Select(role => role.User).Append(Data.Administrator), user => Assert.EndsWith(".test", user.Email, StringComparison.Ordinal));
        Assert.Equal([0.17m, 0.18m], Data.VatRates.Where(rate => rate.Code == SeedDataGenerator.StandardVatCode).OrderBy(rate => rate.ValidFrom).Select(rate => rate.Rate));
    }
}
