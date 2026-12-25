# Monitoring with Elasticsearch and Kibana

All three services send their logs to **Elasticsearch** (a search database) and you read them in **Kibana**
(a web UI on top of it). This is "centralized logging": instead of three console windows, you get one place
where you can search every log line of every service, and follow one order through all of them.

```
Order.Api ─┐
Payment.Api ─┼─ ILogger ─► Serilog ─► console
Inventory.Api ┘                     └─► Elasticsearch :9200  ◄── Kibana :5601  ◄── you, in the browser
```

![Dashboard](monitoring/screenshots/dashboard.png)

## 1. Start Elasticsearch and Kibana

You need **Docker Desktop** running (Windows: install it from docker.com, use the WSL 2 backend).

```powershell
cd C:\Puru\Study\Microservices\2026
docker compose up -d          # first time downloads about 2 GB of images
docker compose ps             # wait until elasticsearch and kibana show "(healthy)"; Kibana can take 20 minutes on an 8 GB laptop
```

`docker-compose.yml` starts three containers:

| Container | What it is | Address |
|---|---|---|
| `elasticsearch` | Stores the logs. Single node, security off (no password, plain http). | http://localhost:9200 |
| `kibana` | The UI. | http://localhost:5601 |
| `kibana-setup` | Runs once, imports the data view, saved searches and dashboard from `monitoring\kibana\saved-objects.ndjson`, then stops. "Exited (0)" is normal. | |

Security is off only because this is a study setup on your own machine. Never expose it like this on a server.

Useful commands:

```powershell
docker compose logs -f kibana        # see what a container is doing
docker compose run --rm kibana-setup # re-import the Kibana objects (overwrites them)
docker compose down                  # stop; the logs are kept in the "esdata" volume
docker compose down -v               # stop and delete all stored logs
```

If Elasticsearch stops right after starting, give Docker Desktop more memory (Settings > Resources, 4 GB or more).

If Kibana stays on "health: starting" or says "unhealthy", it is often just slow because the laptop is short of memory. Check `docker compose logs -f kibana`: if new lines keep appearing, leave it running. Closing Visual Studio and browser tabs helps. If `kibana-setup` did not run, start it by hand with the re-import command above once Kibana is healthy.

## 2. Run the services

Same as before (one terminal each, or Visual Studio with multiple startup projects):

```powershell
dotnet run --project OrderService\Order.Api --launch-profile http
dotnet run --project PaymentService\Payment.Api --launch-profile http
dotnet run --project InventoryService\Inventory.Api --launch-profile http
```

The services work fine without Elasticsearch: they keep logging to the console, and the lines meant for
Elasticsearch are dropped. To switch it off completely, set `"Elasticsearch": { "Enabled": false }` in
`appsettings.json`.

Now place an order (`Order.Api.http`, "Place an order") so there is something to look at.

## 3. Use Kibana

Open http://localhost:5601. Everything below is already created for you.

### The dashboard

Menu (☰) > **Dashboards** > **Microservices overview**. It refreshes every 10 seconds and shows:

- log lines per service over time,
- log levels over time (a jump in Warning/Error is the first thing to notice),
- warnings and errors per service,
- integration events by type (OrderPlaced, PaymentCompleted, StockReserved, ...),
- the latest warnings and errors.

Click a bar or a legend entry to filter the whole dashboard, e.g. to only `payment-service`.

### Discover: searching log lines

Menu > **Discover**, data view **Microservices logs**. Pick a time range at the top right (e.g. "Last 15 minutes").
Open a saved search with **Open** (top bar):

| Saved search | Shows |
|---|---|
| All service logs | Everything, newest first. |
| Errors and warnings | Only Warning, Error, Fatal. |
| Order journey (oldest first) | Lines that have an OrderId. Put one id in the search bar (see below). |
| Messaging: published and consumed events | Lines about Service Bus messages and the outbox. |
| HTTP requests | One line per request with status code and duration. |

The search bar uses **KQL** (Kibana Query Language). Examples:

```
service.name : "payment-service"
log.level : ("Warning" or "Error")
labels.OrderId : "3f2b7c1e-...."
labels.CorrelationId : "my-test-1"
labels.EventType : "OrderPlaced" and service.name : "order-service"
message : *declined*
metadata.StatusCode >= 400
```

Click the arrow at the start of a row to see the whole document with all its fields.

### Following one order through all services

![Order journey](monitoring/screenshots/order-journey.png)

1. Place an order. The response has the header `X-Correlation-ID` (the .http file view in Visual Studio shows
   response headers). You can also send your own: add `X-Correlation-ID: my-test-1` to the request.
2. In Discover open **Order journey (oldest first)** and search `labels.CorrelationId : "my-test-1"`,
   or search by the order: `labels.OrderId : "<orderId from the response>"`.
3. You see, in time order: Order's HTTP request, the OrderPlaced event leaving the outbox, Payment and
   Inventory consuming it, PaymentCompleted coming back to Order.

## 4. What each log line contains

Logs are stored as **ECS** (Elastic Common Schema) documents, a standard set of field names that Kibana understands.
The important fields:

| Field | Meaning |
|---|---|
| `@timestamp` | When it was logged (shown in your local time). |
| `service.name` | `order-service`, `payment-service` or `inventory-service`. |
| `log.level` | Information, Warning, Error, ... |
| `log.logger` | The C# class that logged it (the ILogger category). |
| `message` | The rendered text. |
| `labels.CorrelationId` | One id for a whole chain of work across services (see below). |
| `labels.OrderId` | The order the line is about, when known. |
| `labels.EventType`, `labels.MessageId` | For lines about integration events (outbox, consumers). |
| `labels.*` | Every other text property from the message template, e.g. `{PaymentId}` becomes `labels.PaymentId`. |
| `metadata.*` | Numeric properties, e.g. `metadata.StatusCode`, `metadata.Elapsed`, `metadata.Attempts`. |
| `error.message`, `error.stack_trace` | When an exception was logged. |
| `trace.id`, `span.id` | The .NET Activity ids of the HTTP request. |

The data stream is `logs-microservices-dev` (from `Elasticsearch:Dataset` and `Elasticsearch:Namespace`).
Because the name matches `logs-*-*`, Elasticsearch applies its built-in logs template with the ECS mappings, so
nothing had to be set up by hand.

## 5. How it is built

### Serilog (Api projects only)

`<Svc>.Api\Observability\ObservabilityExtensions.cs` is the only place that knows about Serilog or Elasticsearch.
`Program.cs` calls two methods:

```csharp
builder.AddObservability("order-service"); // Serilog -> console + Elasticsearch, health checks
...
app.UseObservability();                    // correlation id middleware, request logging, /health endpoints
```

- `UseSerilog` replaces the default .NET logger. All existing `ILogger<T>` calls in every layer keep working
  unchanged: Domain, Application and Infrastructure never reference Serilog.
- `Enrich.FromLogContext()` picks up **log scopes** (`ILogger.BeginScope`), which is how Infrastructure adds
  CorrelationId, OrderId and so on without depending on Serilog.
- `WriteTo.Elasticsearch(...)` (package `Elastic.Serilog.Sinks`) buffers log lines and sends them in batches
  with the `_bulk` API, in the background.
- `UseSerilogRequestLogging()` writes ONE line per HTTP request ("HTTP POST /orders responded 201 in 12 ms")
  instead of the many lines ASP.NET Core writes by default.
- `LogEventShaping.cs`: puts the service name in `service.name`, turns Guids into text so ids land in `labels.*`,
  and removes the quotes Serilog would put around text values in `message`.
- Levels are in the `"Serilog"` section of `appsettings.json` (it replaced `"Logging"`). Noisy categories
  (ASP.NET Core, EF Core, Azure SDK, Polly) are set to Warning. Polly's retries and circuit breaker changes are
  logged at Warning, so you still see them.

Packages (all only need Microsoft.Extensions 8.0, so safe on net8): `Serilog.AspNetCore` 8.0.3,
`Elastic.Serilog.Sinks` 9.0.0, `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` 8.0.22.

### Correlation id across services

A **correlation id** is one id that every log line of one piece of work carries, even when the work hops from
service to service through Service Bus.

```
HTTP POST /orders  (X-Correlation-ID: abc, or a new id)
  └─ CorrelationIdMiddleware: CorrelationContext.Current = "abc", log scope CorrelationId=abc
      └─ PlaceOrder -> OutboxEventPublisher stores the row with CorrelationId = "abc"
          └─ OutboxDispatcher -> ServiceBusMessage.CorrelationId = "abc"
              └─ Payment's OrderPlacedConsumer: reads message.CorrelationId -> current = "abc"
                  └─ PaymentCompleted outbox row gets "abc" -> message -> Order's consumer ...
```

Pieces, in each `<Svc>.Infrastructure\Observability\`:

- `CorrelationContext.cs`: holds the current id in an `AsyncLocal`, so it flows through `await`s without being
  passed as a parameter (Application stays unaware of it).
- `LogScopes.cs`: opens the log scopes for an incoming message (`ForIncomingMessage`), an outbox message being
  sent (`ForOutboxMessage`, reads `orderId` from the event JSON) and an order (`ForOrder`).
- `OutboxMessage.CorrelationId`: new nullable column, added by the migration `AddOutboxCorrelationId`
  (applied automatically on startup like the others). The id has to be stored with the event, because the
  dispatcher sends it later on another thread, after the HTTP request is long finished.

Incoming ids (header or message) are only accepted if they are at most 64 plain characters (letters, digits,
`-_.:`); anything else gets a new id, so nobody can inject junk into your logs.

Dead-letter replay keeps the original CorrelationId (the copy is made from the dead message).

### Health checks

Each service now has:

| Endpoint | Checks | Use |
|---|---|---|
| `GET /health/live` | nothing, just "the process answers" | liveness probe (restart if this fails) |
| `GET /health/ready` | database (opens SQLite) + outbox | readiness probe (send traffic only if Healthy) |
| `GET /health` | all checks | |

The outbox check (`OutboxHealthCheck.cs`) reports **Degraded** when messages ran out of attempts or more than
100 are waiting, which usually means Service Bus is down. Example:

```json
{ "status": "Healthy", "checks": {
    "database": { "status": "Healthy" },
    "outbox":   { "status": "Healthy", "description": "0 pending", "data": { "pending": 0, "failed": 0 } } } }
```

Health probe requests are logged at Debug, so they do not flood Kibana.

## 6. Things to try

1. Stop Elasticsearch (`docker compose stop elasticsearch`), place an order, start it again. The services keep
   working. Check in Kibana which lines from the gap arrived and which are missing (the sink only buffers briefly).
2. Place an order with a total above 10000. Payment declines it; search `message : *declined*` in Discover.
3. Send `X-Correlation-ID: lesson-1` on a request and follow it in **Order journey**.
4. Make a chart yourself: Dashboard > Edit > Create visualization, drag `service.name` onto the chart.
   Save it to the dashboard. (To keep it in the repo: Stack Management > Saved objects > Export, and replace
   `monitoring\kibana\saved-objects.ndjson`.)
5. Without Service Bus configured, every published event shows as a Warning ("Service Bus is not configured.
   Would publish ..."). That is expected in log-only mode and disappears once a connection string is set.

## 7. Not included (next steps)

- **Metrics** (request rate, latency percentiles, CPU) and **distributed traces** (a timeline of one request
  across services). The usual next step is OpenTelemetry with the Elastic APM server or an OpenTelemetry
  Collector. The correlation id gives you a simple version of tracing already.
- Log retention: the data stream grows until you run `docker compose down -v`. In real systems an ILM policy
  deletes old data automatically.
- Security (users, TLS) for Elasticsearch and Kibana.
