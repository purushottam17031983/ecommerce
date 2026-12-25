using Inventory.Domain.Common;
using Inventory.Domain.Products;

namespace Inventory.UnitTests;

public class ProductTests
{
    [Fact]
    public void Create_sets_stock_and_nothing_reserved()
    {
        var product = Product.Create("pen", "Blue pen", 10);

        Assert.Equal(10, product.QuantityOnHand);
        Assert.Equal(0, product.QuantityReserved);
        Assert.Equal(10, product.QuantityAvailable);
    }

    [Fact]
    public void Create_with_negative_quantity_is_rejected()
    {
        Assert.Throws<DomainException>(() => Product.Create("pen", "Blue pen", -1));
    }

    [Fact]
    public void Reserve_lowers_available_but_not_on_hand()
    {
        var product = Product.Create("pen", "Blue pen", 10);

        product.Reserve(3);

        Assert.Equal(10, product.QuantityOnHand);
        Assert.Equal(3, product.QuantityReserved);
        Assert.Equal(7, product.QuantityAvailable);
        Assert.Equal(1, product.Version);
    }

    [Fact]
    public void Reserve_more_than_available_is_rejected()
    {
        var product = Product.Create("pen", "Blue pen", 2);

        Assert.Throws<DomainException>(() => product.Reserve(3));
        Assert.Equal(0, product.QuantityReserved);
    }

    [Fact]
    public void Restock_adds_to_on_hand()
    {
        var product = Product.Create("pen", "Blue pen", 2);

        product.Restock(5);

        Assert.Equal(7, product.QuantityOnHand);
        Assert.Throws<DomainException>(() => product.Restock(0));
    }
}
