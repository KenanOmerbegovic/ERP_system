namespace Erp.Seeder.Simulation;

/// <summary>One line of an invoice, storno or credit note, signed: what it adds to revenue and output PDV on its date.</summary>
internal sealed record RevenueFact(DateOnly Date, string Customer, string Article, decimal Net, decimal Vat);

/// <summary>Cost of goods sold, signed: delivered goods add to it, reversed deliveries and returns take from it.</summary>
internal sealed record CostFact(DateOnly Date, string Article, decimal Cost);

/// <summary>One line of a supplier invoice or its storno, signed.</summary>
internal sealed record PurchaseFact(DateOnly Date, string Supplier, string Article, decimal Net, decimal Vat);

internal sealed record StockFact(string Warehouse, string Article, decimal Quantity, decimal Value);

/// <summary>The kinds of confirmed documents that are counted.</summary>
internal static class DocumentKinds
{
    public const string OpeningReceipts = "openingReceipts";
    public const string Transfers = "transfers";
    public const string PurchaseOrders = "purchaseOrders";
    public const string GoodsReceipts = "goodsReceipts";
    public const string GoodsReceiptStornos = "goodsReceiptStornos";
    public const string SupplierInvoices = "supplierInvoices";
    public const string SupplierInvoiceStornos = "supplierInvoiceStornos";
    public const string Offers = "offers";
    public const string OffersRejected = "offersRejected";
    public const string SalesOrders = "salesOrders";
    public const string DeliveryNotes = "deliveryNotes";
    public const string DeliveryNoteStornos = "deliveryNoteStornos";
    public const string SalesInvoices = "salesInvoices";
    public const string SalesInvoiceStornos = "salesInvoiceStornos";
    public const string Returns = "returns";
    public const string ReturnStornos = "returnStornos";
    public const string ValueReductions = "valueReductions";
    public const string ValueReductionStornos = "valueReductionStornos";

    public static readonly IReadOnlyList<string> All =
    [
        OpeningReceipts, Transfers, PurchaseOrders, GoodsReceipts, GoodsReceiptStornos, SupplierInvoices, SupplierInvoiceStornos,
        Offers, OffersRejected, SalesOrders, DeliveryNotes, DeliveryNoteStornos, SalesInvoices, SalesInvoiceStornos,
        Returns, ReturnStornos, ValueReductions, ValueReductionStornos,
    ];

    public static readonly IReadOnlyList<string> Stornos =
        [GoodsReceiptStornos, SupplierInvoiceStornos, DeliveryNoteStornos, SalesInvoiceStornos, ReturnStornos, ValueReductionStornos];
}

/// <summary>
/// What happened in the year, in business codes. The simulator's tally writes one while it trades; the self-checks read
/// another from the database, and the two must agree.
/// </summary>
internal sealed record TradingFacts(
    IReadOnlyList<RevenueFact> Revenue,
    IReadOnlyList<CostFact> Costs,
    IReadOnlyList<PurchaseFact> Purchases,
    IReadOnlyList<StockFact> Stock,
    IReadOnlyDictionary<string, int> Documents);
