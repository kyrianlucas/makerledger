using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using MakerLedger.Core.Importing;

namespace MakerLedger.Infrastructure.Importing;

/// <summary>
/// Reads Etsy's "Order Items" CSV export (one row per item sold) into clean orders.
///
/// Built to survive real-world files:
/// - columns are found by NAME (any order, any case, extra spaces), because Etsy changes the column order;
/// - order-level values (shipping, tax, discount) repeat on every item row: they're taken ONCE per order;
/// - quoted names with commas, quotes and line breaks are handled by CsvHelper;
/// - a bad row never crashes the import: it becomes a problem in the report, with its line number.
/// If any row of an order is bad, the WHOLE order is skipped, so a half-imported order can't hide revenue.
/// Buyer names and addresses are never read.
/// </summary>
public sealed class EtsyCsvOrderSource(Stream csv) : IOrderSource
{
    public const string SourceName = "Etsy CSV";
    private const int MaxNameLength = 300;

    private static readonly string[] DateFormats = ["MM/dd/yy", "M/d/yy", "MM/dd/yyyy", "M/d/yyyy", "yyyy-MM-dd"];

    // Our name for each column -> the header names Etsy has used for it (compared after normalising).
    private static readonly Dictionary<string, string[]> Columns = new()
    {
        ["OrderId"] = ["order id"],
        ["SaleDate"] = ["sale date"],
        ["ItemName"] = ["item name"],
        ["Quantity"] = ["quantity"],
        ["Price"] = ["price"],
        ["Currency"] = ["currency"],
        ["TransactionId"] = ["transaction id"],
        ["Sku"] = ["sku"],
        ["ListingId"] = ["listing id"],
        ["Shipping"] = ["order shipping", "shipping"],
        ["SalesTax"] = ["order sales tax", "sales tax"],
        ["Discount"] = ["discount amount"],
    };

    private static readonly string[] Required = ["OrderId", "SaleDate", "ItemName", "Quantity", "Price", "Currency", "TransactionId"];

    public string Name => SourceName;

    public async Task<OrderSourceResult> ReadOrdersAsync(CancellationToken cancellationToken = default)
    {
        var problems = new List<ImportProblem>();
        var rows = new List<Row>();
        var badOrderIds = new HashSet<string>(StringComparer.Ordinal);

        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            BadDataFound = args => problems.Add(new ImportProblem(args.Context.Parser?.RawRow, null, "Badly quoted text in this row.")),
            MissingFieldFound = null,
            DetectColumnCountChanges = false,
        };

        using var reader = new StreamReader(csv, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        using var parser = new CsvReader(reader, config);

        if (!await parser.ReadAsync() || !parser.ReadHeader() || parser.HeaderRecord is null)
        {
            return new([], [new ImportProblem(null, null, "The file is empty.")], 0);
        }

        var index = MapColumns(parser.HeaderRecord);
        var missing = Required.Where(c => !index.ContainsKey(c)).ToList();
        if (missing.Count > 0)
        {
            var names = string.Join(", ", missing.Select(m => $"'{Columns[m][0]}'"));
            return new([], [new ImportProblem(1, null, $"This doesn't look like an Etsy \"Order Items\" export: missing column(s) {names}.")], 0);
        }

        var rowsRead = 0;
        while (await parser.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            rowsRead++;
            var line = parser.Parser.RawRow;
            string Get(string column) => index.TryGetValue(column, out var i) ? (parser.GetField(i) ?? "").Trim() : "";

            var orderId = Get("OrderId");
            if (orderId.Length == 0)
            {
                problems.Add(new ImportProblem(line, null, "Row has no Order ID, so it can't be matched to an order."));
                continue;
            }

            var error = TryParseRow(Get, line, orderId, out var row);
            if (error is not null)
            {
                problems.Add(new ImportProblem(line, orderId, error));
                badOrderIds.Add(orderId);
                continue;
            }

            rows.Add(row!);
        }

        var orders = new List<ImportedOrder>();
        foreach (var group in rows.GroupBy(r => r.OrderId, StringComparer.Ordinal))
        {
            if (badOrderIds.Contains(group.Key))
            {
                problems.Add(new ImportProblem(group.First().Line, group.Key, "Order skipped because one of its rows has a problem. Fix the file and import it again."));
                continue;
            }

            var currencies = group.Select(r => r.Currency).Distinct().ToList();
            if (currencies.Count > 1)
            {
                problems.Add(new ImportProblem(group.First().Line, group.Key, $"Order skipped: its rows use different currencies ({string.Join(", ", currencies)})."));
                continue;
            }

            var items = new List<ImportedOrderItem>();
            var seenTransactions = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in group)
            {
                if (!seenTransactions.Add(r.TransactionId))
                {
                    problems.Add(new ImportProblem(r.Line, group.Key, $"Duplicate row for transaction {r.TransactionId} ignored."));
                    continue;
                }

                items.Add(new ImportedOrderItem(r.TransactionId, r.ListingId, r.Sku, r.ItemName, r.Quantity, r.Price));
            }

            // Order-level values repeat on every item row: take them once, from the first row.
            var first = group.First();
            orders.Add(new ImportedOrder(group.Key, first.Date, first.Currency, first.Discount, first.Shipping, first.SalesTax, items));
        }

        return new OrderSourceResult(orders, problems.OrderBy(p => p.LineNumber ?? 0).ToList(), rowsRead);
    }

    private static Dictionary<string, int> MapColumns(string[] headers)
    {
        var normalised = headers.Select(Normalise).ToList();
        var index = new Dictionary<string, int>();
        foreach (var (ourName, etsyNames) in Columns)
        {
            var position = etsyNames.Select(n => normalised.IndexOf(n)).FirstOrDefault(i => i >= 0, -1);
            if (position >= 0)
            {
                index[ourName] = position;
            }
        }

        return index;
    }

    /// <summary>"  SALE  DATE " -> "sale date" (also strips a stray byte-order mark).</summary>
    private static string Normalise(string header) =>
        string.Join(' ', header.Replace("﻿", "", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .ToLowerInvariant();

    private static string? TryParseRow(Func<string, string> get, int line, string orderId, out Row? row)
    {
        row = null;

        var dateText = get("SaleDate");
        if (!DateOnly.TryParseExact(dateText, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return $"Sale Date '{dateText}' isn't a valid date (Etsy uses MM/DD/YY).";
        }

        var qtyText = get("Quantity");
        if (!int.TryParse(qtyText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity) || quantity <= 0)
        {
            return $"Quantity '{qtyText}' must be a whole number above 0.";
        }

        if (!TryParseMoney(get("Price"), out var price))
        {
            return $"Price '{get("Price")}' isn't a valid amount.";
        }

        var currency = get("Currency").ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper))
        {
            return $"Currency '{get("Currency")}' should be a 3-letter code like CAD or USD.";
        }

        var transactionId = get("TransactionId");
        if (transactionId.Length == 0)
        {
            return "Row has no Transaction ID.";
        }

        var name = get("ItemName").ReplaceLineEndings(" ");
        if (name.Length == 0)
        {
            return "Row has no Item Name.";
        }

        if (!TryParseOptionalMoney(get("Shipping"), out var shipping)
            || !TryParseOptionalMoney(get("SalesTax"), out var tax)
            || !TryParseOptionalMoney(get("Discount"), out var discount))
        {
            return "Shipping, sales tax or discount isn't a valid amount.";
        }

        long? listingId = long.TryParse(get("ListingId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : null;
        var sku = get("Sku");

        row = new Row(line, orderId, date, currency, transactionId, listingId, sku.Length == 0 ? null : sku,
            name.Length > MaxNameLength ? name[..MaxNameLength] : name, quantity, price, shipping, tax, discount);
        return null;
    }

    /// <summary>Accepts "89.00", "$1,049.00", "CA$12.50". Etsy exports always use "." for decimals.</summary>
    private static bool TryParseMoney(string text, out decimal amount)
    {
        var cleaned = new string(text.Where(c => char.IsAsciiDigit(c) || c is '.' or '-').ToArray());
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount) && amount >= 0;
    }

    private static bool TryParseOptionalMoney(string text, out decimal amount)
    {
        amount = 0m;
        return text.Length == 0 || TryParseMoney(text, out amount);
    }

    private sealed record Row(
        int Line, string OrderId, DateOnly Date, string Currency, string TransactionId, long? ListingId, string? Sku,
        string ItemName, int Quantity, decimal Price, decimal Shipping, decimal SalesTax, decimal Discount);
}
