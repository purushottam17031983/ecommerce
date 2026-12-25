using Inventory.Domain.Products;

namespace Inventory.Application.Products;

public sealed record ProductDto(string Id, string Name, int QuantityOnHand, int QuantityReserved, int QuantityAvailable)
{
    public static ProductDto From(Product product) => new(
        product.Id, product.Name, product.QuantityOnHand, product.QuantityReserved, product.QuantityAvailable);
}
