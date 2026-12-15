using MakerLedger.Core.Entities;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Tests.Persistence;

/// <summary>
/// Uses EF's in-memory provider: fast and good for checking logic like "seed only once".
/// (It doesn't enforce SQL rules such as unique indexes; those are covered by DbModelTests.)
/// </summary>
public class DevDataSeederTests
{
    private const string OwnerId = "user-1";

    private static MakerLedgerDbContext CreateInMemoryContext() =>
        new(new DbContextOptionsBuilder<MakerLedgerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()) // a fresh, empty database per test
            .Options);

    [Fact]
    public async Task Seed_EmptyDatabase_CreatesTwoDemoShops()
    {
        await using var db = CreateInMemoryContext();

        await DevDataSeeder.SeedAsync(db, OwnerId);

        Assert.Equal(2, await db.Shops.CountAsync());
    }

    [Fact]
    public async Task Seed_RunTwice_DoesNotDuplicateAnything()
    {
        await using var db = CreateInMemoryContext();

        await DevDataSeeder.SeedAsync(db, OwnerId);
        await DevDataSeeder.SeedAsync(db, OwnerId);

        Assert.Equal(2, await db.Shops.CountAsync());
    }

    [Fact]
    public async Task Seed_AllShopsBelongToTheGivenOwner()
    {
        await using var db = CreateInMemoryContext();

        await DevDataSeeder.SeedAsync(db, OwnerId);

        Assert.All(await db.Shops.ToListAsync(), s => Assert.Equal(OwnerId, s.OwnerId));
    }

    [Fact]
    public async Task Seed_DigitalProducts_HaveNoStock()
    {
        await using var db = CreateInMemoryContext();

        await DevDataSeeder.SeedAsync(db, OwnerId);

        var digital = await db.Products.Where(p => p.Kind == ProductKind.Digital).ToListAsync();
        Assert.NotEmpty(digital);
        Assert.All(digital, p => Assert.Null(p.StockQuantity));
    }
}
