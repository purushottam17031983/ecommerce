# Payment Service (Clean Architecture + Azure Service Bus)

A small .NET 8 microservice that works with the Order service next to it. It listens for `OrderPlaced`,
charges the order through a **simulated** payment gateway, stores the payment in its own SQLite database,
and publishes `PaymentCompleted` so the Order service can mark the order as paid.

It uses exactly the same structure and choices as the Order service, so you can compare the two side by side.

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
PaymentService/             (solution folder PaymentService in Microservices.sln)
  Payment.Domain          Entities and business rules. No dependencies at all.
    Payments/Payment.cs       Aggregate root: Start(), Complete(), Fail()
    Payments/Events/          PaymentCompleted, PaymentFailed (domain events)
  Payment.Application     Use cases and ports (interfaces). Depends only on Domain.
    Abstractions/             IPaymentRepository, IPaymentGateway, IEventPublisher, IClock   <- ports
    IntegrationEvents/        OrderPlacedIntegrationEvent (in), PaymentCompletedIntegrationEvent (out)
    Payments/                 ProcessPaymentHandler, GetPaymentHandler
  Payment.Infrastructure  Adapters that implement the ports. Depends on Application.
    Messaging/                OrderPlacedConsumer (hosted service), ServiceBusEventPublisher
    Payments/                 SimulatedPaymentGateway
    Persistence/              PaymentDbContext, SqlitePaymentRepository, EF Core mapping and migrations
  Payment.Api             Minimal API + composition root (Program.cs). Depends on Application + Infrastructure.
tests/
  Payment.UnitTests       xUnit tests: domain, use case (fakes), SQLite repository, message contracts.
```

Dependencies always point inwards:

```
Api ──► Infrastructure ──► Application ──► Domain
 └──────────────────────────►┘
```

## How the two services talk

```
 Order service                                             Payment service
 ─────────────                                             ───────────────
 POST /orders
   └─► publishes OrderPlaced ──► topic: order-events
                                   │ subscription: payment-service
                                   ▼
                                 OrderPlacedConsumer ─► ProcessPaymentHandler
                                                          ├─ Payment.Start()      (saved as Pending)
                                                          ├─ IPaymentGateway.ChargeAsync()  (simulated)
                                                          ├─ Complete() or Fail() (saved)
                                                          └─ publishes PaymentCompleted
                                   ┌──────────────────────────────┘
                                   ▼
                                 topic: payment-events
                                   │ subscription: order-service
                                   ▼
 PaymentCompletedConsumer ─► order.Status = Paid
```

### Message contracts

Both services send JSON in camelCase, with `Subject` = event type, `MessageId` = `eventId` and
`ContentType = application/json`. Each service keeps its own copy of the records (no shared DLL), so
`MessageContractTests` pins the JSON shape.

| Event | Topic | Subject | Body |
|---|---|---|---|
| OrderPlaced (in) | `order-events` | `OrderPlaced` | `eventId`, `occurredOnUtc`, `orderId`, `customerId`, `total` |
| PaymentCompleted (out) | `payment-events` | `PaymentCompleted` | `eventId`, `occurredOnUtc`, `orderId`, `paymentId` (string), `amount` |

`amount` is always the order `total`; the Order service rejects a payment whose amount does not match.

### Settling messages (same rules as the Order service)

* Paid **or declined** → **Complete** (a declined card is a normal outcome, not a bad message)
* Unknown subject, bad JSON, missing `orderId`, broken business rule (negative total) → **Dead-letter**
* Any other exception (database down, publish failed) → **Abandon**, so Service Bus redelivers it

### Idempotency (at-least-once delivery)

* One payment per order: a unique index on `Payments.OrderId`.
* Same `OrderPlaced` again and the payment is already **Completed** → no second charge, but
  `PaymentCompleted` is published again (in case the first publish was lost). The Order service ignores a
  repeat of the same `paymentId`, so this is safe.
* Already **Failed** → nothing happens. **Pending** (a crash happened mid-way) → it is charged again. A real
  gateway would receive the payment id as an idempotency key so that never charges twice.
* `PaymentFailed` is recorded in the database but not published yet, because the Order service has no
  consumer for it (it would dead-letter an unknown subject).

### The simulated gateway

`SimulatedPaymentGateway` moves no money. It waits `ProcessingDelayMs`, approves any amount up to
`ApproveUpTo` and declines the rest. Change them in `appsettings.json`:

```json
"PaymentGateway": { "ApproveUpTo": 10000, "ProcessingDelayMs": 500 }
```

To try a decline, place an order whose total is above 10000.

## Prerequisites

* [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
* The Service Bus namespace you created for the Order service (Standard tier). Without it the API still runs.

## 1. Add the Service Bus subscription

The topics `order-events` and `payment-events` already exist from the Order service. Payment only needs
its own subscription on `order-events`:

Azure Portal: your namespace → topic `order-events` → **+ Subscription** → name `payment-service`.

Or with the Azure CLI (PowerShell):

```powershell
$rg = "rg-microservices-study"
$ns = "sb-orders-<your-unique-name>"

az servicebus topic subscription create -g $rg --namespace-name $ns --topic-name order-events -n payment-service
```

Each subscription gets its own copy of every message, so the Order service's `debug` subscription and
`payment-service` both receive `OrderPlaced`.

## 2. Configure the connection string (not in code)

Settings live in the `ServiceBus` section of `PaymentService/Payment.Api/appsettings.json`; the `ConnectionString` there
is deliberately empty. Use **user secrets** (this project has its own secrets id, `payment-service-study-2026`):

```powershell
cd C:\Puru\Study\Microservices\2026\PaymentService\Payment.Api
dotnet user-secrets set "ServiceBus:ConnectionString" "Endpoint=sb://<namespace>.servicebus.windows.net/;SharedAccessKeyName=...;SharedAccessKey=..."
```

You can reuse the same connection string as the Order service. An environment variable
`ServiceBus__ConnectionString` also works.

If it is empty, the app logs a warning, does not consume `OrderPlaced`, and only logs `PaymentCompleted`.

## Database (SQLite + EF Core)

Payments are stored in **their own** SQLite file, `payments.db` (`ConnectionStrings:PaymentsDb`),
created next to the running app (`PaymentService\Payment.Api` with `dotnet run`). The Payment service never reads
`orders.db`: each microservice owns its data and shares it only through events.

* Table: `Payments`, with a unique index on `OrderId`. Mapping:
  `Payment.Infrastructure/Persistence/Configurations/PaymentConfiguration.cs`.
* Migrations are in `Persistence/Migrations` and are applied automatically at startup.
  Delete `payments.db` to start over.

When you change the model, add a migration (`dotnet-ef` is pinned in `.config/dotnet-tools.json`):

```powershell
cd C:\Puru\Study\Microservices\2026
dotnet tool restore
dotnet ef migrations add <Name> --project PaymentService\Payment.Infrastructure --startup-project PaymentService\Payment.Api --output-dir Persistence\Migrations
```

## 3. Build, test and run

```powershell
cd C:\Puru\Study\Microservices\2026
dotnet build
dotnet test                  # all 44 tests; or: dotnet test tests\Payment.UnitTests
dotnet run --project PaymentService\Payment.Api --launch-profile http
```

Swagger UI opens at http://localhost:5081/swagger (the Order service uses 5080, so both can run at once).
`PaymentService/Payment.Api/Payment.Api.http` has ready-made requests.

Endpoints:

| Method | Path | What |
|---|---|---|
| GET | `/payments/{paymentId}` | One payment |
| GET | `/payments/by-order/{orderId}` | The payment for an order |
| POST | `/dev/simulate-order-placed` | **Development only.** Runs the same use case as the consumer, so you can try it without Azure. Body: `{ "orderId": "...", "customerId": "...", "total": 51.50 }` |

## 4. Try the full flow (both services)

Open two terminals:

```powershell
# Terminal 1
cd C:\Puru\Study\Microservices\2026
dotnet run --project OrderService\Order.Api --launch-profile http

# Terminal 2
cd C:\Puru\Study\Microservices\2026
dotnet run --project PaymentService\Payment.Api --launch-profile http
```

1. **Place an order** (Order service):

   ```powershell
   curl -X POST http://localhost:5080/orders -H "Content-Type: application/json" `
     -d '{ "customerId": "customer-42", "lines": [ { "productId": "book-ddd", "quantity": 1, "unitPrice": 45.50 } ] }'
   ```

2. **Watch the Payment log**: `Simulated gateway approved 45.50 ...` then
   `Published PaymentCompleted ... to payment-events`.

3. **Check the payment**: `GET http://localhost:5081/payments/by-order/<orderId>` → `"status": "Completed"`.

4. **Check the order**: `GET http://localhost:5080/orders/<orderId>` → `"status": "Paid"`.

5. **Try a decline**: place an order with `unitPrice` 20000. The payment is `Failed`, and the order stays `Placed`.

6. **Try a bad message**: in Service Bus Explorer, send a message to `order-events` with subject `OrderPlaced`
   and invalid JSON, then look at the `payment-service` subscription's **dead-letter** queue.

## Things to explore next

* **Outbox pattern**: done, see [RESILIENCE.md](../RESILIENCE.md). Next idea there: an *inbox* table to drop duplicate messages by id.
* **PaymentFailed**: publish it, add a consumer in the Order service, and cancel the order (a simple saga).
* **Subscription filter**: add a SQL filter `sys.Label = 'OrderPlaced'` to `payment-service`, so other event
  types on `order-events` never reach this service.
* **Real gateway**: write a new `IPaymentGateway` adapter (e.g. a Stripe or Razorpay test account); Domain and
  Application stay the same.

## Note on naming

The root namespace is `Payment` and the aggregate class is also `Payment`. Outside the Domain project,
files use an alias: `using PaymentEntity = Payment.Domain.Payments.Payment;` (same as `OrderEntity`).
