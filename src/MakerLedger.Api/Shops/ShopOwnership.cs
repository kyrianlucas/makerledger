using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Api.Shops;

public static class ShopOwnership
{
    /// <summary>
    /// The one check every /api/shops/{shopId}/... endpoint does first.
    /// If it's false the endpoint answers 404, the same as for a shop that doesn't exist.
    /// </summary>
    public static Task<bool> UserOwnsShopAsync(this MakerLedgerDbContext db, string userId, int shopId, CancellationToken ct) =>
        db.Shops.AnyAsync(s => s.Id == shopId && s.OwnerId == userId, ct);
}
