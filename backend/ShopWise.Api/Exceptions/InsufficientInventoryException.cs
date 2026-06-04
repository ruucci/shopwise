namespace ShopWise.Api.Exceptions;

/// <summary>
/// Exception thrown when order placement fails due to insufficient product inventory.
/// </summary>
public class InsufficientInventoryException : Exception
{
    public List<InventoryError> InventoryErrors { get; }

    public InsufficientInventoryException(List<InventoryError> errors)
        : base("One or more items in your order have insufficient inventory.")
    {
        InventoryErrors = errors;
    }
}

/// <summary>
/// Represents an inventory shortage for a specific product.
/// </summary>
public class InventoryError
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int RequestedQuantity { get; set; }
    public int AvailableQuantity { get; set; }
}
