using System.Text.Json;
using Inventory.Application.IntegrationEvents;

namespace Inventory.UnitTests;

/// <summary>
/// Each service keeps its own copy of the message records. These tests pin the JSON
/// (camelCase, JsonSerializerDefaults.Web), so a rename that would break another service
/// fails the build instead of failing at runtime.
/// </summary>
public class MessageContractTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public void OrderPlaced_without_lines_from_an_older_Order_service_is_still_readable()
    {
        // What the Order service sent before it added lines.
        const string json = """
            {
              "eventId": "6f1c1a52-6d43-4b8e-9a3e-2b6f2a3c9d10",
              "occurredOnUtc": "2026-12-13T10:00:00Z",
              "orderId": "3f2504e0-4f89-11d3-9a0c-0305e82c3301",
              "customerId": "customer-42",
              "total": 51.50,
              "eventType": "OrderPlaced"
            }
            """;

        var evt = JsonSerializer.Deserialize<OrderPlacedIntegrationEvent>(json, Json)!;

        Assert.Equal(Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301"), evt.OrderId);
        Assert.Null(evt.Lines);
    }

    [Fact]
    public void OrderPlaced_from_the_Order_service_with_lines_is_understood()
    {
        const string json = """
            {
              "eventId": "6f1c1a52-6d43-4b8e-9a3e-2b6f2a3c9d10",
              "occurredOnUtc": "2026-12-13T10:00:00Z",
              "orderId": "3f2504e0-4f89-11d3-9a0c-0305e82c3301",
              "customerId": "customer-42",
              "total": 51.50,
              "lines": [ { "productId": "book-ddd", "quantity": 1, "unitPrice": 45.50 } ]
            }
            """;

        var evt = JsonSerializer.Deserialize<OrderPlacedIntegrationEvent>(json, Json)!;

        var line = Assert.Single(evt.Lines!);
        Assert.Equal("book-ddd", line.ProductId);
        Assert.Equal(1, line.Quantity);
    }

    [Fact]
    public void StockReserved_json_shape()
    {
        var evt = new StockReservedIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), Guid.NewGuid(),
            [new ReservedLine("pen", 3)]);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(evt, Json));
        var root = doc.RootElement;

        Assert.Equal(evt.OrderId, root.GetProperty("orderId").GetGuid());
        Assert.Equal(evt.ReservationId, root.GetProperty("reservationId").GetGuid());
        Assert.Equal("pen", root.GetProperty("lines")[0].GetProperty("productId").GetString());
        Assert.Equal(3, root.GetProperty("lines")[0].GetProperty("quantity").GetInt32());
    }

    [Fact]
    public void StockReservationFailed_json_shape()
    {
        var evt = new StockReservationFailedIntegrationEvent(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), Guid.NewGuid(), "Out of stock");

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(evt, Json));
        var root = doc.RootElement;

        Assert.Equal(evt.OrderId, root.GetProperty("orderId").GetGuid());
        Assert.Equal("Out of stock", root.GetProperty("reason").GetString());
    }
}
