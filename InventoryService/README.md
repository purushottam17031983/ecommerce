# Inventory Service (Clean Architecture + Azure Service Bus)

A small .NET 8 microservice that works with the Order and Payment services next to it. It keeps the stock
level of each product, listens for `OrderPlaced`, **reserves stock** for every order (all lines or none),
stores the result in its own SQLite database, and publishes `StockReserved` or `StockReservationFailed`.

It uses the same structure and choices as the Order and Payment services, so you can compare them side by side.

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
InventoryService/             (solution folder InventoryService in Microservices.sln)
  Inventory.Domain          Entities and business rules. No dependencies at all.
    Products/Product.cs           Aggregate root: Create(), Restock(), Reserve(); OnHand / Reserved / Available
    Reservations/StockReservation.cs  Aggregate root: Create() reserves every line or rejects the order
    Reservations/Events/          StockReserved, StockReservationFailed (domain events)
  Inventory.Application     Use cases and ports (interfaces). Depends only on Domain.
    Abstractions/                 IProductRepository, IStockReservationRepository, IUnitOfWork,
                                  IEventPublisher, IClock   <- ports
    IntegrationEvents/            OrderPlaced (in), StockReserved and StockReservationFailed (out)
    Products/                     CreateProduct, RestockProduct, GetProducts
    Reservations/                 ReserveStockHandler, GetReservationHandler
  Inventory.Infrastructure  Adapters that implement the ports. Depends on Application.
    Messaging/                    OrderPlacedConsumer (hosted service), ServiceBusEventPublisher
    Persistence/                  InventoryDbContext (also the IUnitOfWork), repositories, mapping, migrations
  Inventory.Api             Minimal API + composition root (Program.cs). Depends on Application + Infrastructure.
tests/
  Inventory.UnitTests       xUnit tests (22): domain, use case (fakes), SQLite mapping and concurrency, message contracts.
```

Dependencies always point inwards:

```
Api ──► Infrastructure ──► Application ──► Domain
 └──────────────────────────►┘
```

## How it fits with the other services

```
 Order service                                    Inventory service
 ─────────────                                    ─────────────────
 POST /orders
   └─► publishes OrderPlaced ──► topic: order-events
                                   │ subscription: payment-service   ──► Payment service
                                   │ subscription: inventory-service
                                   ▼
                                 OrderPlacedConsumer ─► ReserveStockHandler
                                                          ├─ load the products in the order
                                                          ├─ StockReservation.Create()  (all lines or none)
                                                          ├─ save reservation + stock    (one transaction)
                                                          └─ publish StockReserved / StockReservationFailed
                                                                   │
                                                                   ▼
                                                          topic: inventory-events
                                                          (nobody consumes it yet)
```

Each subscription gets its own copy of every message, so Payment and Inventory both receive every `OrderPlaced`.

### Message contracts

All services send camelCase JSON with `Subject` = event type, `MessageId` = `eventId` and
`ContentType = application/json`. Each service keeps its own copy of the records (no shared DLL), so
`MessageContractTests` pins the JSON shape.

| Event | Topic | Subject | Body |
|---|---|---|---|
| OrderPlaced (in) | `order-events` | `OrderPlaced` | `eventId`, `occurredOnUtc`, `orderId`, `customerId`, `total`, `lines[]` (`productId`, `quantity`, `unitPrice`) |
| StockReserved (out) | `inventory-events` | `StockReserved` | `eventId`, `occurredOnUtc`, `orderId`, `reservationId`, `lines[]` (`productId`, `quantity`) |
| StockReservationFailed (out) | `inventory-events` | `StockReservationFailed` | `eventId`, `occurredOnUtc`, `orderId`, `reservationId`, `reason` |

The Order service was changed to include `lines` in `OrderPlaced` for this service. The Payment service
ignores the extra field. An `OrderPlaced` without lines (from an older Order build) is still read, and the
reservation is rejected with "The order has no lines to reserve."

### Stock model

* `QuantityOnHand`: units in the warehouse. `QuantityReserved`: units promised to orders.
  `QuantityAvailable = OnHand - Reserved` is what can still be sold.
* Reserving only moves units into `Reserved`. Shipping (lowering `OnHand`) and releasing a reservation
  when an order is cancelled are good next steps (see below).
* Starter stock is seeded by the first migration: `book-ddd` (10), `pen` (100), `notebook` (25). These match
  the product ids in the Order service's sample request.

### Settling messages (same rules as Order and Payment)

* Reserved **or rejected** → **Complete** (out of stock is a normal outcome, not a bad message)
* Unknown subject, bad JSON, missing `orderId`, broken business rule (quantity 0) → **Dead-letter**
* Stock changed by another message at the same moment (`DbUpdateConcurrencyException`) → **Abandon**,
  so Service Bus redelivers it and it is tried again with fresh numbers
* Any other exception (database locked, publish failed) → **Abandon**

### Idempotency and concurrency

* One reservation per order: a unique index on `StockReservations.OrderId`. The same `OrderPlaced` again
  never reserves twice; the stored outcome is published again (in case the first publish was lost).
* `Product.Version` is an EF Core **concurrency token**. Two messages that both read "1 left" cannot both
  reserve it: the second `SaveChanges` fails and that message is retried. A test shows this.

### Aggregate boundaries

`StockReservation.Create()` changes several `Product` aggregates at once. Strict DDD says "one aggregate per
transaction"; here they all live in one small SQLite database and are saved in one transaction through
`IUnitOfWork`, which keeps the all-or-nothing rule simple. That is why this service has a unit of work while
Order and Payment save inside their repositories.

## Prerequisites

* [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
* The Service Bus namespace from the Order service (Standard tier). Without it the API still runs.

## 1. Add the Service Bus subscription and topic

Azure Portal: your namespace →
* topic `order-events` → **+ Subscription** → name `inventory-service`
* **+ Topic** → name `inventory-events` (add a subscription such as `debug` to see the messages)

Or with the Azure CLI (PowerShell):

```powershell
$rg = "rg-microservices-study"
$ns = "sb-orders-<your-unique-name>"

az servicebus topic subscription create -g $rg --namespace-name $ns --topic-name order-events -n inventory-service
az servicebus topic create -g $rg --namespace-name $ns -n inventory-events
az servicebus topic subscription create -g $rg --namespace-name $ns --topic-name inventory-events -n debug
```

## 2. Configure the connection string (not in code)

Settings live in the `ServiceBus` section of `InventoryService/Inventory.Api/appsettings.json`; `ConnectionString` is
deliberately empty. Use **user secrets** (secrets id `inventory-service-study-2026`):

```powershell
cd C:\Puru\Study\Microservices\2026\InventoryService\Inventory.Api
dotnet user-secrets set "ServiceBus:ConnectionString" "Endpoint=sb://<namespace>.servicebus.windows.net/;SharedAccessKeyName=...;SharedAccessKey=..."
```

You can reuse the Order service's connection string. If it is empty, the app logs a warning, does not consume
`OrderPlaced`, and only logs the events it would publish.

## Database (SQLite + EF Core)

Stock and reservations live in **their own** SQLite file, `inventory.db` (`ConnectionStrings:InventoryDb`),
created next to the running app. Inventory never reads `orders.db` or `payments.db`.

* Tables: `Products`, `StockReservations` (unique index on `OrderId`), `StockReservationLines`.
* Migrations are in `Persistence/Migrations` and are applied at startup. Delete `inventory.db` to start over
  with the seeded stock.

When you change the model, add a migration:

```powershell
cd C:\Puru\Study\Microservices\2026
dotnet tool restore
dotnet ef migrations add <Name> --project InventoryService\Inventory.Infrastructure --startup-project InventoryService\Inventory.Api --output-dir Persistence\Migrations
```

## 3. Build, test and run

```powershell
cd C:\Puru\Study\Microservices\2026
dotnet build
dotnet test                  # all 44 tests; or: dotnet test tests\Inventory.UnitTests
dotnet run --project InventoryService\Inventory.Api --launch-profile http
```

Swagger UI opens at http://localhost:5082/swagger. `InventoryService/Inventory.Api/Inventory.Api.http` has ready-made requests.

| Method | Path | What |
|---|---|---|
| GET | `/products` | All products with on hand / reserved / available |
| GET | `/products/{id}` | One product |
| POST | `/products` | Add a product: `{ "id": "mug", "name": "Coffee mug", "initialQuantity": 5 }` |
| POST | `/products/{id}/restock` | Goods arrived: `{ "quantity": 10 }` |
| GET | `/reservations/by-order/{orderId}` | The reservation for an order (Reserved or Rejected, with reason) |
| POST | `/dev/simulate-order-placed` | **Development only.** Runs the same use case as the consumer, without Azure. Body: `{ "orderId": "...", "lines": [ { "productId": "pen", "quantity": 3 } ] }` |

## 4. Try the full flow (three services)

```powershell
# Terminal 1
cd C:\Puru\Study\Microservices\2026
dotnet run --project OrderService\Order.Api --launch-profile http

# Terminal 2
cd C:\Puru\Study\Microservices\2026
dotnet run --project PaymentService\Payment.Api --launch-profile http

# Terminal 3
cd C:\Puru\Study\Microservices\2026
dotnet run --project InventoryService\Inventory.Api --launch-profile http
```

1. Place an order on the Order service (`POST http://localhost:5080/orders`, sample in `Order.Api.http`).
2. The Inventory log shows `Reservation ... is Reserved` and `Published StockReserved ... to inventory-events`.
3. `GET http://localhost:5082/reservations/by-order/<orderId>` → `"status": "Reserved"`;
   `GET http://localhost:5082/products/book-ddd` → `quantityReserved` went up.
4. Order 50 `book-ddd` → the reservation is `Rejected` with "Not enough stock", and `StockReservationFailed` is published.
5. Order a product that does not exist (`"productId": "laptop"`) → `Rejected`, "Unknown product".

## Things to explore next

* **React to inventory events**: have the Order service consume `StockReservationFailed` and cancel the order,
  and have Payment wait for `StockReserved` before charging (a choreographed saga).
* **Release and ship**: `Product.Release()` when an order is cancelled; `Product.Ship()` lowers both OnHand and Reserved.
* **Outbox pattern**: done, see [RESILIENCE.md](../RESILIENCE.md). Next idea there: an *inbox* table to drop duplicate messages by id.
* **Subscription filter**: `sys.Label = 'OrderPlaced'` on `inventory-service`.
