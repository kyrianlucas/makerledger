using System.ComponentModel.DataAnnotations;

namespace MakerLedger.Api.Shops;

// "Contracts" = the exact JSON shapes the API sends and receives.
// We never send EF entities directly: that would leak fields (like OwnerId) and tie the API to the database layout.

public sealed record ShopDto(
    int Id,
    string Name,
    string CurrencyCode,
    long? EtsyShopId,
    DateTimeOffset CreatedAt,
    int ProductCount);

/// <summary>
/// Body for POST /api/shops and PUT /api/shops/{id}. [ApiController] returns 400 automatically if it's invalid.
/// Note: on a record, validation attributes go on the constructor parameters (no "property:" target),
/// otherwise ASP.NET Core throws at runtime.
/// </summary>
public sealed record SaveShopRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Use a 3-letter currency code like CAD or USD.")] string CurrencyCode,
    [Range(1, long.MaxValue)] long? EtsyShopId);
