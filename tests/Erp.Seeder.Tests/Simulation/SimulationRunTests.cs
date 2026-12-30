using Erp.Seeder.Simulation;

namespace Erp.Seeder.Tests.Simulation;

/// <summary>FR-GEN-01, FR-GEN-02 and FR-GEN-03 end to end. Needs Docker running.</summary>
public sealed class SimulationRunTests(SimulatedYears years) : IClassFixture<SimulatedYears>
{
    [Fact]
    public void FR_GEN_01_a_small_year_succeeds_and_all_self_checks_pass()
    {
        Assert.True(years.First.ExitCode == SeedRun.Succeeded, years.First.Output);
        Assert.Contains("Self-checks passed", years.First.Output, StringComparison.Ordinal);
        Assert.Empty(years.Other.Problems);
    }

    [Fact]
    public void FR_GEN_01_the_year_has_every_kind_of_document_and_both_kinds_of_tracked_goods()
    {
        var (data, facts) = (years.Other.Data, years.Other.Tally.Facts);
        Assert.All(DocumentKinds.All, kind => Assert.True(facts.Documents.GetValueOrDefault(kind) > 0, $"No {kind}."));
        Assert.Equal(12, facts.Revenue.Select(fact => fact.Date.Month).Distinct().Count());
        foreach (var tracking in new[] { Modules.Core.Domain.Articles.TrackingType.Lot, Modules.Core.Domain.Articles.TrackingType.Serial })
        {
            var tracked = data.Articles.Where(article => article.Tracking == tracking).Select(article => article.Code).ToHashSet();
            Assert.Contains(facts.Costs, fact => tracked.Contains(fact.Article));
            Assert.Contains(facts.Purchases, fact => tracked.Contains(fact.Article));
        }
    }

    [Fact]
    public void FR_GEN_02_the_same_seed_gives_the_same_answers_and_another_seed_others()
    {
        Assert.NotEmpty(years.First.Answers);
        Assert.Equal(years.First.Answers, years.Second.Answers);
        Assert.NotEqual(years.First.Answers, ExpectedAnswers.From(years.Other.Tally.Facts, years.Other.Data, years.OtherOptions).ToJson());
    }

    [Theory]
    [InlineData("Outbox:", "UPDATE sales.outbox_messages SET processed_at = NULL WHERE id = (SELECT min(id::text)::uuid FROM sales.outbox_messages)")]
    [InlineData("differs from its movements", "UPDATE warehouse.stock_items SET value = value + 1 WHERE id = (SELECT id FROM warehouse.stock_items WHERE quantity > 0 LIMIT 1)")]
    [InlineData("Average cost:", "UPDATE warehouse.stock_movements SET value = value - 1 WHERE id = (SELECT m.id FROM warehouse.stock_movements m JOIN warehouse.stock_documents d ON d.id = m.document_id WHERE d.type = 'Issue' AND d.reverses_document_id IS NULL LIMIT 1)")]
    [InlineData("Negative stock:", "UPDATE warehouse.stock_movements SET quantity = 0.0001 WHERE posted_at < '2025-01-02' AND quantity > 0")]
    [InlineData("Numbering: invoices", "UPDATE sales.sales_invoices SET number = 'IFK-2025-99999' WHERE number = 'IFK-2025-00010'")]
    [InlineData("Stock documents:", "UPDATE warehouse.stock_documents SET source_document_id = gen_random_uuid() WHERE id = (SELECT id FROM warehouse.stock_documents WHERE source_module = 'sales' LIMIT 1)")]
    [InlineData("Stornos:", "UPDATE sales.sales_invoice_lines SET unit_price = unit_price + 1 WHERE id = (SELECT l.id FROM sales.sales_invoice_lines l JOIN sales.sales_invoices i ON i.id = l.invoice_id WHERE i.reverses_invoice_id IS NOT NULL LIMIT 1)")]
    [InlineData("Invoice totals:", "UPDATE sales.sales_invoice_lines SET vat_rate = 0.17 WHERE id = (SELECT id FROM sales.sales_invoice_lines WHERE vat_rate = 0.18 LIMIT 1)")]
    [InlineData("Command log:", "UPDATE warehouse.command_log SET document_id = NULL, payload_hash = NULL WHERE id = (SELECT id FROM warehouse.command_log LIMIT 1)")]
    [InlineData("Tally, cost of goods sold", "UPDATE sales.delivery_note_lines SET cost_value = cost_value + 1 WHERE id = (SELECT id FROM sales.delivery_note_lines LIMIT 1)")]
    [InlineData("Margin of article group", "UPDATE core.articles SET article_group_id = (SELECT g.id FROM core.article_groups g WHERE g.id <> articles.article_group_id LIMIT 1) WHERE id = (SELECT article_id FROM sales.sales_invoice_lines LIMIT 1)")]
    public async Task FR_GEN_03_a_changed_record_fails_its_check(string expected, string sql) =>
        Assert.Contains(await years.CheckAfterAsync(sql), problem => problem.Contains(expected, StringComparison.Ordinal));
}
