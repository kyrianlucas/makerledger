namespace MakerLedger.Core.Entities;

/// <summary>One Etsy shop. A user can own several (e.g. a jewellery shop and a digital-prints shop).</summary>
public class Shop
{
    public int Id { get; set; }

    /// <summary>
    /// Id of the user who owns this shop (an ASP.NET Core Identity user).
    /// Every query for shops filters on this, so users only ever see their own.
    /// </summary>
    public required string OwnerId { get; set; }

    public required string Name { get; set; }

    /// <summary>Etsy's numeric shop id. Optional until the Etsy API integration exists.</summary>
    public long? EtsyShopId { get; set; }

    /// <summary>The currency the shop sells in on Etsy, as an ISO code like "CAD" or "USD".</summary>
    public required string CurrencyCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public List<Product> Products { get; set; } = [];
    public List<Material> Materials { get; set; } = [];
    public List<Order> Orders { get; set; } = [];
    public List<FeeSchedule> FeeSchedules { get; set; } = [];
    public List<ImportBatch> ImportBatches { get; set; } = [];
}
