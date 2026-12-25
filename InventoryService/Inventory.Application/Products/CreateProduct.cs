using Inventory.Application.Abstractions;
using Inventory.Domain.Common;
using Inventory.Domain.Products;

namespace Inventory.Application.Products;

public sealed record CreateProductCommand(string Id, string Name, int InitialQuantity);

/// <summary>Use case: add a new product to the catalogue of stock.</summary>
public sealed class CreateProductHandler
{
    private readonly IProductRepository _products;
    private readonly IUnitOfWork _unitOfWork;

    public CreateProductHandler(IProductRepository products, IUnitOfWork unitOfWork)
    {
        _products = products;
        _unitOfWork = unitOfWork;
    }

    public async Task<ProductDto> HandleAsync(CreateProductCommand command, CancellationToken cancellationToken)
    {
        var product = Product.Create(command.Id, command.Name, command.InitialQuantity);

        if (await _products.GetByIdAsync(product.Id, cancellationToken) is not null)
            throw new DomainException($"Product '{product.Id}' already exists.");

        _products.Add(product);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ProductDto.From(product);
    }
}
