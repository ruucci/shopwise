using Microsoft.EntityFrameworkCore;
using ShopWise.Api.Data;
using ShopWise.Api.DTOs;
using ShopWise.Api.Exceptions;
using ShopWise.Api.Models;

namespace ShopWise.Api.Services;

public class OrderService
{
    private readonly AppDbContext _db;

    public OrderService(AppDbContext db) => _db = db;

    public async Task<OrderResponse?> CreateFromCartAsync(int userId)
    {
        // Retrieve cart with row locking to prevent race conditions
        var cart = await _db.Carts
            .FromSqlRaw("SELECT * FROM carts WHERE user_id = {0} FOR UPDATE", userId)
            .Include(c => c.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync();

        if (cart is null || !cart.Items.Any())
            return null;

        // Use cart ID as idempotency key to prevent duplicate orders from the same cart
        string idempotencyKey = cart.Id.ToString();

        // Check if an order with this cart ID already exists (using row lock)
        // This prevents the same cart from being checked out multiple times
        var existingOrder = await _db.Orders
            .FromSqlRaw(
                "SELECT * FROM orders WHERE user_id = {0} AND idempotency_key = {1} FOR UPDATE NOWAIT",
                userId,
                idempotencyKey)
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync();

        if (existingOrder is not null)
            return MapOrder(existingOrder);

        // Simulate payment gateway latency.
        // With row locking, concurrent requests will wait for the lock instead of both reading stale data.
        await Task.Delay(2000);

        // Begin transaction to validate inventory and create order atomically
        using (var transaction = await _db.Database.BeginTransactionAsync())
        {
            try
            {
                // Validate inventory for all items - lock product rows to prevent concurrent updates
                var inventoryErrors = new List<InventoryError>();
                var cartItemsList = cart.Items.ToList();

                foreach (var item in cartItemsList)
                {
                    // Lock product row and check current stock
                    var product = await _db.Products
                        .FromSqlRaw("SELECT * FROM products WHERE id = {0} FOR UPDATE", item.ProductId)
                        .FirstOrDefaultAsync();

                    if (product is null)
                    {
                        inventoryErrors.Add(new InventoryError
                        {
                            ProductId = item.ProductId,
                            ProductName = "Unknown Product",
                            RequestedQuantity = item.Quantity,
                            AvailableQuantity = 0
                        });
                        continue;
                    }

                    // Check if sufficient stock is available
                    if (product.Stock < item.Quantity)
                    {
                        inventoryErrors.Add(new InventoryError
                        {
                            ProductId = product.Id,
                            ProductName = product.Name,
                            RequestedQuantity = item.Quantity,
                            AvailableQuantity = product.Stock
                        });
                    }
                }

                // If any inventory issues, rollback and throw exception
                if (inventoryErrors.Any())
                {
                    await transaction.RollbackAsync();
                    throw new InsufficientInventoryException(inventoryErrors);
                }

                // Inventory validation passed - create order
                double total = cart.Items.Sum(i => i.Product!.Price * i.Quantity);

                var order = new Order
                {
                    UserId = userId,
                    IdempotencyKey = idempotencyKey,
                    TotalAmount = total,
                    Status = "pending"
                };
                _db.Orders.Add(order);
                await _db.SaveChangesAsync();

                // Add order items and update product stock
                foreach (var item in cartItemsList)
                {
                    _db.OrderItems.Add(new OrderItem
                    {
                        OrderId = order.Id,
                        ProductId = item.ProductId,
                        Quantity = item.Quantity,
                        UnitPrice = item.Product!.Price
                    });

                    item.Product!.Stock -= item.Quantity;
                }

                cart.Items.Clear();
                await _db.SaveChangesAsync();

                // Commit transaction
                await transaction.CommitAsync();

                return await GetByIdAsync(userId, order.Id);
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
    }

    public async Task<List<OrderResponse>> GetUserOrdersAsync(int userId)
    {
        var orders = await _db.Orders
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return orders.Select(MapOrder).ToList();
    }

    public async Task<OrderResponse?> GetByIdAsync(int userId, int orderId)
    {
        var order = await _db.Orders
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId);

        return order is null ? null : MapOrder(order);
    }

    private static OrderResponse MapOrder(Order o) => new(
        o.Id,
        o.Status,
        o.TotalAmount,
        o.CreatedAt,
        o.Items.Select(i => new OrderItemResponse(
            i.ProductId,
            i.Product?.Name ?? "Unknown",
            i.Quantity,
            i.UnitPrice,
            i.UnitPrice * i.Quantity
        )).ToList()
    );
}
