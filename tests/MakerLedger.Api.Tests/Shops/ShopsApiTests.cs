using System.Net;
using System.Net.Http.Json;
using MakerLedger.Api.Shops;
using MakerLedger.Api.Tests.Infrastructure;

namespace MakerLedger.Api.Tests.Shops;

[Collection(SqlServerTestGroup.Name)]
public class ShopsApiTests(SqlServerApiFactory factory)
{
    private static readonly Uri ShopsUri = new("/api/shops", UriKind.Relative);

    private static Uri ShopUri(int id) => new($"/api/shops/{id}", UriKind.Relative);

    private static async Task<ShopDto> CreateShopAsync(HttpClient client, string name, string currency = "CAD")
    {
        var response = await client.PostAsJsonAsync(ShopsUri, new { name, currencyCode = currency });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ShopDto>())!;
    }

    [Fact]
    public async Task NewUser_HasNoShops()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);

        var shops = await client.GetFromJsonAsync<List<ShopDto>>(ShopsUri);

        Assert.NotNull(shops);
        Assert.Empty(shops);
    }

    [Fact]
    public async Task Create_TrimsNameAndUppercasesCurrency_AndReturnsLocation()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);

        var response = await client.PostAsJsonAsync(ShopsUri, new { name = "  Jade Studio  ", currencyCode = "cad" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var shop = (await response.Content.ReadFromJsonAsync<ShopDto>())!;
        Assert.Equal("Jade Studio", shop.Name);
        Assert.Equal("CAD", shop.CurrencyCode);
        Assert.Equal(ShopUri(shop.Id).OriginalString, response.Headers.Location!.AbsolutePath, ignoreCase: true);
    }

    [Theory]
    [InlineData("", "CAD")]          // missing name
    [InlineData("Shop", "CA")]       // currency too short
    [InlineData("Shop", "C4D")]      // currency not letters
    public async Task Create_InvalidInput_Returns400(string name, string currency)
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);

        var response = await client.PostAsJsonAsync(ShopsUri, new { name, currencyCode = currency });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_SameNameTwice_Returns409()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        await CreateShopAsync(client, "Prints");

        var again = await client.PostAsJsonAsync(ShopsUri, new { name = "Prints", currencyCode = "USD" });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task TwoUsers_CanUseTheSameShopName()
    {
        using var alice = await TestUsers.LoggedInClientAsync(factory);
        using var bob = await TestUsers.LoggedInClientAsync(factory);

        await CreateShopAsync(alice, "My Shop");
        await CreateShopAsync(bob, "My Shop");
    }

    [Fact]
    public async Task List_ShowsOnlyMyShops()
    {
        using var alice = await TestUsers.LoggedInClientAsync(factory);
        using var bob = await TestUsers.LoggedInClientAsync(factory);
        await CreateShopAsync(alice, "Alice Watches");
        await CreateShopAsync(alice, "Alice Prints", "USD");
        await CreateShopAsync(bob, "Bob Candles");

        var aliceShops = (await alice.GetFromJsonAsync<List<ShopDto>>(ShopsUri))!;

        Assert.Equal(["Alice Prints", "Alice Watches"], aliceShops.Select(s => s.Name)); // sorted by name
    }

    [Fact]
    public async Task SomeoneElsesShop_IsInvisible_AndUntouchable()
    {
        using var alice = await TestUsers.LoggedInClientAsync(factory);
        using var bob = await TestUsers.LoggedInClientAsync(factory);
        var aliceShop = await CreateShopAsync(alice, "Alice Only");

        var get = await bob.GetAsync(ShopUri(aliceShop.Id));
        var put = await bob.PutAsJsonAsync(ShopUri(aliceShop.Id), new { name = "Stolen", currencyCode = "CAD" });
        var delete = await bob.DeleteAsync(ShopUri(aliceShop.Id));

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);

        // And Alice's shop is exactly as she left it.
        var stillThere = (await alice.GetFromJsonAsync<ShopDto>(ShopUri(aliceShop.Id)))!;
        Assert.Equal("Alice Only", stillThere.Name);
    }

    [Fact]
    public async Task Update_ChangesMyShop()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shop = await CreateShopAsync(client, "Old Name");

        var response = await client.PutAsJsonAsync(ShopUri(shop.Id), new { name = "New Name", currencyCode = "usd", etsyShopId = 12345678 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ShopDto>())!;
        Assert.Equal(("New Name", "USD", (long?)12345678), (updated.Name, updated.CurrencyCode, updated.EtsyShopId));
    }

    [Fact]
    public async Task Delete_MyShop_RemovesIt()
    {
        using var client = await TestUsers.LoggedInClientAsync(factory);
        var shop = await CreateShopAsync(client, "Temporary");

        var delete = await client.DeleteAsync(ShopUri(shop.Id));

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ShopUri(shop.Id))).StatusCode);
    }
}
