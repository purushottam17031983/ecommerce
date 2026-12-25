using Inventory.Application.Abstractions;

namespace Inventory.Application.Products;

/// <summary>Queries: all products, or one product, with their stock levels.</summary>
public sealed class GetProductsHandler
{
    private readonly IProductRepository _products;

    public GetProductsHandler(IProductRepository products) => _products = products;

    public async Task<IReadOnlyList<ProductDto>> HandleAllAsync(CancellationToken cancellationToken) =>
        (await _products.ListAsync(cancellationToken)).Select(ProductDto.From).ToList();

    public async Task<ProductDto?> HandleAsync(string productId, CancellationToken cancellationToken)
    {
        var product = await _products.GetByIdAsync(productId, cancellationToken);
        return product is null ? null : ProductDto.From(product);
    }
}
