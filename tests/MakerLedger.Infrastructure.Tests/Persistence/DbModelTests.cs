using MakerLedger.Core.Entities;
using MakerLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MakerLedger.Infrastructure.Tests.Persistence;

/// <summary>
/// Checks the database model without needing a running SQL Server.
/// The connection string below is never opened: EF only needs to know the provider is SQL Server.
/// </summary>
public class DbModelTests
{
    private static MakerLedgerDbContext CreateSqlServerContext() =>
        new(new DbContextOptionsBuilder<MakerLedgerDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options);

    [Fact]
    public void Migrations_AreUpToDateWithTheModel()
    {
        // Fails if someone changes an entity but forgets "dotnet ef migrations add".
        using var db = CreateSqlServerContext();

        Assert.False(db.Database.HasPendingModelChanges(), "The model has changes that aren't in a migration yet.");
    }

    [Theory]
    [InlineData(typeof(Order), new[] { nameof(Order.ShopId), nameof(Order.EtsyOrderId) })]
    [InlineData(typeof(OrderItem), new[] { nameof(OrderItem.OrderId), nameof(OrderItem.EtsyTransactionId) })]
    public void DuplicateGuards_AreUniqueIndexes(Type entity, string[] columns)
    {
        using var db = CreateSqlServerContext();
        var entityType = db.Model.FindEntityType(entity)!;

        var index = entityType.GetIndexes()
            .SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual(columns));

        Assert.NotNull(index);
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void MoneyColumns_UseDecimalWithTwoPlaces()
    {
        using var db = CreateSqlServerContext();
        var total = db.Model.FindEntityType(typeof(Order))!.FindProperty(nameof(Order.OrderTotal))!;

        Assert.Equal(18, total.GetPrecision());
        Assert.Equal(2, total.GetScale());
    }
}
