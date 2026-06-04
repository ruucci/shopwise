using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopWise.Api.Data;
using ShopWise.Api.DTOs;
using ShopWise.Api.Exceptions;
using ShopWise.Api.Services;

namespace ShopWise.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly OrderService _orders;
    private readonly AppDbContext _db;

    public OrdersController(OrderService orders, AppDbContext db)
    {
        _orders = orders;
        _db = db;
    }

    private int UserId =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetMyOrders()
    {
        var orders = await _orders.GetUserOrdersAsync(UserId);
        return Ok(orders);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetOrder(int id)
    {
        var order = await _orders.GetByIdAsync(UserId, id);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpPost]
    public async Task<IActionResult> PlaceOrder()
    {
        try
        {
            var order = await _orders.CreateFromCartAsync(UserId);
            return order is null ? BadRequest(new { message = "Cart is empty." }) : Ok(order);
        }
        catch (InsufficientInventoryException ex)
        {
            var inventoryErrors = ex.InventoryErrors
                .Select(e => new InventoryErrorResponse(
                    e.ProductId,
                    e.ProductName,
                    e.RequestedQuantity,
                    e.AvailableQuantity
                ))
                .ToList();

            var errorResponse = new OrderErrorResponse(
                "Unable to place order due to insufficient inventory for one or more items.",
                inventoryErrors
            );

            return BadRequest(errorResponse);
        }
    }

    [HttpGet("search")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> SearchOrders([FromQuery] string term)
    {

        // call Service method to OrderService.cs to search orders by status
        var orders = await _db.Orders
            .FromSqlRaw($"SELECT * FROM orders WHERE status LIKE '%{term}%'")
            .ToListAsync();

        return Ok(orders);
    }
}
