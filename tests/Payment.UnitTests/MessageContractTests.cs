using System.Text.Json;
using Payment.Application.IntegrationEvents;

namespace Payment.UnitTests;

/// <summary>
/// The Order service and this service each keep their own copy of the message records.
/// These tests pin the JSON both sides use (camelCase, JsonSerializerDefaults.Web), so a rename
/// here that would break the other service fails the build instead of failing at runtime.
/// </summary>
public class MessageContractTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public void PaymentCompleted_has_the_fields_the_Order_service_reads()
    {
        var evt = new PaymentCompletedIntegrationEvent(
            Guid.NewGuid(), new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc), Guid.NewGuid(), "pay-1", 45.5m);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(evt, Json));
        var root = doc.RootElement;

        Assert.Equal(evt.EventId, root.GetProperty("eventId").GetGuid());
        Assert.Equal(evt.OrderId, root.GetProperty("orderId").GetGuid());
        Assert.Equal("pay-1", root.GetProperty("paymentId").GetString());
        Assert.Equal(45.5m, root.GetProperty("amount").GetDecimal());
        Assert.True(root.TryGetProperty("occurredOnUtc", out _));
    }

    [Fact]
    public void OrderPlaced_json_from_the_Order_service_is_understood()
    {
        // Same shape the Order service's ServiceBusEventPublisher sends.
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
        Assert.Equal("customer-42", evt.CustomerId);
        Assert.Equal(51.50m, evt.Total);
    }
}
