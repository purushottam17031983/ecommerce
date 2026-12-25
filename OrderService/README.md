# Order Service (Clean Architecture + Azure Service Bus)

A small .NET 8 microservice for learning Clean Architecture. It places orders, stores them in SQLite, publishes an
`OrderPlaced` event to Azure Service Bus, and listens for `PaymentCompleted` to mark orders as paid.

## Where it lives

All three services share one solution, `Microservices.sln`, in the study folder:

```
C:\Puru\Study\Microservices\2026\
  Microservices.sln     <- one solution, one solution folder per service
  OrderService\         <- Order service      (port 5080)
  PaymentService\       <- Payment service    (port 5081)
  InventoryService\     <- Inventory service  (port 5082)
  tests\                <- Order.UnitTests, Payment.UnitTests, Inventory.UnitTests
```

Run every `dotnet` command below from `C:\Puru\Study\Microservices\2026`.

## Solution layout

```
OrderService/             (solution folder OrderService in Microservices.sln)
  Order.Domain          Entities and business rules. No dependencies at all.
    Orders/Order.cs         Aggregate root: Place(), MarkAsPaid()
    Orders/OrderLine.cs
    Orders/Events/          OrderPlaced, OrderPaid (domain events)
  Order.Application     Use cases and ports (interfaces). Depends only on Domain.
    Abstractions/           IOrderRepository, IEventPublisher, IClock   <- ports
    IntegrationEvents/      OrderPlacedIntegrationEvent, PaymentCompletedIntegrationEvent
    Orders/                 PlaceOrderHandler, MarkOrderPaidHandler, GetOrderHandler
  Order.Infrastructure  Adapters that implement the ports. Depends on Application.
    Messaging/              ServiceBusEventPublisher, PaymentCompletedConsumer (hosted service)
    Persistence/            OrderDbContext, SqliteOrderRepository, EF Core mapping and migrations
  Order.Api             Minimal API + composition root (Program.cs). Depends on Application + Infrastructure.
tests/
  Order.UnitTests       xUnit tests for the domain and use cases (fakes) and the SQLite repository.
```

Dependencies always point inwards:

```
Api ──► Infrastructure ──► Application ──► Domain
 └──────────────────────────►┘
```

The Domain and Application projects do not reference Azure, ASP.NET Core or any database.
That is the whole point: you can swap Service Bus for RabbitMQ, or the in-memory store for SQL,
by writing a new adapter in Infrastructure. (That is exactly how SQLite replaced the first in-memory store.)

## How the messaging works

```
            POST /orders
Client ───────────────────► Order.Api ─► PlaceOrderHandler ─► IEventPublisher
                                                                  │ (ServiceBusEventPublisher)
                                                                  ▼
                                                  topic: order-events   (Subject = "OrderPlaced")
                                                                  │
                                                                  ▼
                                                   Payment service (not in this repo)
                                                                  │
                                                                  ▼
                                                  topic: payment-events (Subject = "PaymentCompleted")
                                                                  │ subscription: order-service
                                                                  ▼
                           PaymentCompletedConsumer ─► MarkOrderPaidHandler ─► order.Status = Paid
```

* **Publishing**: `ServiceBusEventPublisher` sends JSON with `MessageId = EventId`,
  `Subject = event type` and `ContentType = application/json`.
* **OrderPlaced body**: `eventId`, `occurredOnUtc`, `orderId`, `customerId`, `total` and `lines`
  (`productId`, `quantity`, `unitPrice`). The Payment service uses `total`; the Inventory service
  (`..\inventory`) reserves stock from `lines`.
* **Consuming**: `PaymentCompletedConsumer` is a `BackgroundService` using `ServiceBusProcessor`
  with `AutoCompleteMessages = false`, so each message is settled explicitly:
  * success → **Complete**
  * bad JSON, unknown subject, unknown order, broken business rule → **Dead-letter** (retrying will not help)
  * any other exception → **Abandon**, so Service Bus redelivers it; after `MaxDeliveryCount`
    attempts (10 by default) it lands in the dead-letter queue.
* **Idempotency**: Service Bus delivers *at least once*, so `Order.MarkAsPaid` ignores a repeat of the
  same payment.

## Prerequisites

* [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
* An Azure subscription (only needed for real messaging; the API runs without it)
* Optional: [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli)

## 1. Create the Service Bus resources

Topics need the **Standard** tier (Basic only has queues).

Azure Portal: create a *Service Bus namespace* (Standard) → add topic `order-events` → add topic
`payment-events` → inside `payment-events` add subscription `order-service`.

Or with the Azure CLI (PowerShell, change the names to your own):

```powershell
$rg = "rg-microservices-study"
$ns = "sb-orders-<your-unique-name>"

az group create -n $rg -l centralindia
az servicebus namespace create -g $rg -n $ns --sku Standard
az servicebus topic create -g $rg --namespace-name $ns -n order-events
az servicebus topic create -g $rg --namespace-name $ns -n payment-events
az servicebus topic subscription create -g $rg --namespace-name $ns --topic-name payment-events -n order-service

# Connection string for local development
az servicebus namespace authorization-rule keys list -g $rg --namespace-name $ns `
  -n RootManageSharedAccessKey --query primaryConnectionString -o tsv
```

To see the `OrderPlaced` messages, also add a subscription to `order-events`, for example
`debug` (`az servicebus topic subscription create ... --topic-name order-events -n debug`).
A topic with no subscriptions simply drops the messages.

## 2. Configure the connection string (not in code)

All settings live in the `ServiceBus` section of `OrderService/Order.Api/appsettings.json`. The
`ConnectionString` there is deliberately empty. Store the real value in **user secrets** so it never
gets committed:

```powershell
cd OrderService\Order.Api
dotnet user-secrets set "ServiceBus:ConnectionString" "Endpoint=sb://<namespace>.servicebus.windows.net/;SharedAccessKeyName=...;SharedAccessKey=..."
```

Other ways to provide it, all read by the standard .NET configuration system:

* Environment variable: `ServiceBus__ConnectionString` (double underscore)
* In Azure App Service / Container Apps: an app setting with the same name, ideally a Key Vault reference

If the connection string is empty, the app still starts: it logs a warning, events are only written
to the log (`LoggingEventPublisher`) and the consumer is not started.

## Database (SQLite + EF Core)

Orders are stored in a SQLite file through EF Core. The connection string is in
`OrderService/Order.Api/appsettings.json`:

```json
"ConnectionStrings": { "OrdersDb": "Data Source=orders.db" }
```

* The file `orders.db` is created next to the running app (in `OrderService\Order.Api` with `dotnet run`).
  Delete it to start with an empty database.
* Tables: `Orders` and `OrderLines`. The mapping is in
  `Order.Infrastructure/Persistence/Configurations/OrderConfiguration.cs`, so the Domain classes have
  no EF attributes. `OrderLine` is mapped as an *owned* collection because it only exists inside an order.
* The schema comes from EF Core **migrations** (`Persistence/Migrations`). They are applied
  automatically when the API starts.
* To look inside the file, use [DB Browser for SQLite](https://sqlitebrowser.org/) or the
  VS Code *SQLite Viewer* extension.

When you change the model, add a migration (the `dotnet-ef` tool is pinned in `.config/dotnet-tools.json`):

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project OrderService\Order.Infrastructure --startup-project OrderService\Order.Api --output-dir Persistence\Migrations
```

## 3. Build, test and run

```powershell
cd C:\Puru\Study\Microservices\2026
dotnet build
dotnet test                  # all 44 tests; or: dotnet test tests\Order.UnitTests
dotnet run --project OrderService\Order.Api --launch-profile http
```

Swagger UI opens at http://localhost:5080/swagger. You can also use `OrderService/Order.Api/Order.Api.http`
from Visual Studio or VS Code (REST Client).

## 4. Try the full flow

1. **Place an order**

   ```powershell
   curl -X POST http://localhost:5080/orders -H "Content-Type: application/json" `
     -d '{ "customerId": "customer-42", "lines": [ { "productId": "book-ddd", "quantity": 1, "unitPrice": 45.50 } ] }'
   ```

   Response: `{ "orderId": "..." }`. The log shows `Published OrderPlaced ... to order-events`.

2. **See the event**: Azure Portal → your namespace → topic `order-events` → subscription `debug`
   → *Service Bus Explorer* → *Peek from start*.

3. **Pretend to be the Payment service**: Portal → topic `payment-events` → *Service Bus Explorer*
   → *Send messages*. Set **Content type** `application/json`, and under *Advanced properties*
   set **Label/Subject** to `PaymentCompleted`. Body (use your orderId, and the order total as amount):

   ```json
   {
     "eventId": "6f1c1a52-6d43-4b8e-9a3e-2b6f2a3c9d10",
     "occurredOnUtc": "2026-12-13T10:00:00Z",
     "orderId": "<orderId from step 1>",
     "paymentId": "pay-001",
     "amount": 45.50
   }
   ```

4. **Check the order**: `GET http://localhost:5080/orders/<orderId>` now shows `"status": "Paid"`.

5. **Try failure cases**: send a wrong `amount`, a random `orderId`, or invalid JSON, then look at the
   `order-service` subscription's **dead-letter** queue in Service Bus Explorer to see the reason.

## Things to explore next

* **Outbox pattern**: done, see [RESILIENCE.md](../RESILIENCE.md). Next idea there: an *inbox* table to drop duplicate messages by id.
* **Bigger database**: swap `UseSqlite` for `UseSqlServer` or `UseNpgsql` and regenerate the migrations; Domain and Application do not change.
* **Passwordless auth**: replace the connection string with `new ServiceBusClient("<ns>.servicebus.windows.net", new DefaultAzureCredential())`
  (package `Azure.Identity`) and give your identity the *Azure Service Bus Data Owner* role.
* **Duplicate detection**: enable it on the `order-events` topic; the publisher already sets `MessageId`.
* **Integration tests**: `Program` is `public partial`, so `WebApplicationFactory<Program>` works.

## Note on naming

The root namespace is `Order` and the aggregate class is also `Order`. Outside the Domain project,
`Order` therefore means the namespace, so files use an alias:
`using OrderEntity = Order.Domain.Orders.Order;`.
