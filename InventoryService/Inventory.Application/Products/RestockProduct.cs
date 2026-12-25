using Inventory.Application.Abstractions;

namespace Inventory.Application.Products;

public sealed record RestockProductCommand(string ProductId, int Quantity);

/// <summary>Use case: goods arrived at the warehouse. Returns null when the product does not exist.</summary>
public sealed class RestockProductHandler
{
    private readonly IProductRepository _products;
    private readonly IUnitOfWork _unitOfWork;

    public RestockProductHandler(IProductRepository products, IUnitOfWork unitOfWork)
    {
        _products = products;
        _unitOfWork = unitOfWork;
    }

    public async Task<ProductDto?> HandleAsync(RestockProductCommand command, CancellationToken cancellationToken)
    {
        var product = await _products.GetByIdAsync(command.ProductId, cancellationToken);
        if (product is null)
            return null;

        product.Restock(command.Quantity);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ProductDto.From(product);
    }
}
