# Microservices study (.NET 8, Clean Architecture, Azure Service Bus)

Three small services that talk to each other only through events on Azure Service Bus. Each one owns its own
SQLite database. They all live in one solution, `Microservices.sln`.

## Folder layout

```
C:\Puru\Study\Microservices\2026\
  Microservices.sln           One solution. Solution folders: OrderService, PaymentService, InventoryService
  .config\dotnet-tools.json   dotnet-ef (shared by all services)
  docker-compose.yml          Elasticsearch + Kibana for logs (see MONITORING.md)
  monitoring\kibana\          Kibana data view, saved searches and dashboard (imported automatically)
  OrderService\               Order.Domain, Order.Application, Order.Infrastructure, Order.Api        (port 5080)
  PaymentService\             Payment.Domain, Payment.Application, Payment.Infrastructure, Payment.Api (port 5081)
  InventoryService\           Inventory.Domain, Inventory.Application, Inventory.Infrastructure, Inventory.Api (port 5082)
  tests\
    Order.UnitTests
    Payment.UnitTests
    Inventory.UnitTests
```

Each service folder has its own README with the details: [Order](OrderService/README.md),
[Payment](PaymentService/README.md), [Inventory](InventoryService/README.md).

## How they talk

```
Order ──OrderPlaced──► topic order-events ──┬─ subscription payment-service   ──► Payment
                                            └─ subscription inventory-service ──► Inventory
Payment ──PaymentCompleted──► topic payment-events ── subscription order-service ──► Order
Inventory ──StockReserved / StockReservationFailed──► topic inventory-events  (no consumer yet)
```

## Build, test and run

```powershell
cd C:\Puru\Study\Microservices\2026
dotnet build
dotnet test                      # 123 tests across the three test projects

# one terminal per service
dotnet run --project OrderService\Order.Api --launch-profile http
dotnet run --project PaymentService\Payment.Api --launch-profile http
dotnet run --project InventoryService\Inventory.Api --launch-profile http
```

In Visual Studio, open `Microservices.sln`, right-click the solution, choose **Configure Startup Projects**,
pick **Multiple startup projects** and set the three `*.Api` projects to **Start**.

## Resilience (retry, circuit breaker, dead letters, outbox)

All three services use Polly for retry and circuit breaker around publishing, database calls and message
handling, and dead-letter messages that keep failing. Failed messages can be listed and replayed with
`GET /admin/dead-letters` and `POST /admin/dead-letters/replay` (Development only).
Outgoing events go through a transactional outbox (`OutboxMessages` table + background dispatcher), so an
event is never lost when Service Bus is down; see `GET /admin/outbox`.
How it works and why: [RESILIENCE.md](RESILIENCE.md).

## Monitoring (Elasticsearch + Kibana)

Every service logs through Serilog to the console and to Elasticsearch. Each log line carries `service.name`,
`labels.CorrelationId` (one id per order journey, passed along on Service Bus messages) and `labels.OrderId`.
`docker compose up -d` starts Elasticsearch and Kibana; open http://localhost:5601 and the dashboard
**Microservices overview**. Health checks: `GET /health/live` and `GET /health/ready` on each service.
Step-by-step guide: [MONITORING.md](MONITORING.md).
