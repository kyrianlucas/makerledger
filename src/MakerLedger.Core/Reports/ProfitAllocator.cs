using MakerLedger.Core.Fees;

namespace MakerLedger.Core.Reports;

/// <summary>One item of an order, for splitting the order's profit between products.</summary>
/// <param name="Key">What to group by: the product id, or the SKU/name of an item that matched no product.</param>
public sealed record AllocationLine(string Key, int Quantity, decimal LineTotal, decimal MaterialCostCad);

/// <summary>One item's share of the order, in CAD.</summary>
public sealed record AllocatedProfit(string Key, int Quantity, decimal RevenueCad, decimal FeesCad, decimal MaterialsCad, decimal PostageCad)
{
    public decimal ProfitCad => RevenueCad - FeesCad - MaterialsCad - PostageCad;
}

/// <summary>
/// "How much did each product earn?" Fees, shipping income and postage belong to the ORDER, not to one item,
/// so for an order with a $89 watch and a $79 watch we split them by each item's share of the price (89/168 and 79/168).
/// Materials aren't split: each item brings its own recipe cost.
///
/// Rounding: each share is rounded to the cent and the LAST item gets whatever is left,
/// so the products always add up exactly to the order (no pennies appear or disappear).
/// </summary>
public static class ProfitAllocator
{
    public static IReadOnlyList<AllocatedProfit> Allocate(ProfitBreakdown order, IReadOnlyList<AllocationLine> lines)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return [];
        }

        var itemsTotal = lines.Sum(l => l.LineTotal);
        var totalQuantity = lines.Sum(l => l.Quantity);

        // Share of the order. If everything was free (100% coupon), split by quantity instead of dividing by zero.
        decimal Share(AllocationLine l) => itemsTotal > 0 ? l.LineTotal / itemsTotal
            : totalQuantity > 0 ? (decimal)l.Quantity / totalQuantity
            : 1m / lines.Count;

        var result = new List<AllocatedProfit>(lines.Count);
        decimal revenueSoFar = 0, feesSoFar = 0, materialsSoFar = 0, postageSoFar = 0;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var isLast = i == lines.Count - 1;

            var revenue = isLast ? order.RevenueCad - revenueSoFar : FeeCalculator.RoundToCents(order.RevenueCad * Share(line));
            var fees = isLast ? order.TotalFeesCad - feesSoFar : FeeCalculator.RoundToCents(order.TotalFeesCad * Share(line));
            var materials = isLast ? order.MaterialCostCad - materialsSoFar : FeeCalculator.RoundToCents(line.MaterialCostCad);
            var postage = isLast ? order.ShippingLabelCostCad - postageSoFar : FeeCalculator.RoundToCents(order.ShippingLabelCostCad * Share(line));

            revenueSoFar += revenue;
            feesSoFar += fees;
            materialsSoFar += materials;
            postageSoFar += postage;

            result.Add(new AllocatedProfit(line.Key, line.Quantity, revenue, fees, materials, postage));
        }

        return result;
    }
}
