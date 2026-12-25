# Resilience: retry, circuit breaker, failed messages and the outbox

All three services follow the same design. The code lives only in each service's **Infrastructure** project
(`Resilience\`, `Outbox\`, `Persistence\Resilient*.cs`, `Messaging\`). Domain did not change, and Application
still only talks to `IOrderRepository`, `IEventPublisher` and so on, with no idea Polly exists. The one
Application change is for the outbox: handlers queue their event before they save (see below).

Package: `Polly.Extensions` 8.9.1 (brings `Polly.Core`). It only needs Microsoft.Extensions 8.0, so it is safe
on net8. `Microsoft.Extensions.Resilience` was not used: its current versions need Microsoft.Extensions 10.x,
the same trap as Azure.Messaging.ServiceBus 7.21+.

## The building blocks

| Strategy | What it does | Why |
|---|---|---|
| **Retry** | Tries again after a short wait. Waits grow exponentially (200 ms, 400 ms, 800 ms) with random jitter. | Most cloud errors are brief: a busy SQLite file, Service Bus throttling, a network blip. |
| **Circuit breaker** | Counts failures. If 50% of at least 10 calls in 30 s fail, it "opens" for `BreakDuration` and every call fails at once with `BrokenCircuitException`. Then it lets one trial call through ("half-open"); success closes it again. | When something is really down, retrying only adds load and makes every caller wait. Failing fast protects both sides. |
| **Timeout** (publishing only) | Gives up a single send after 10 s. | So one stuck call cannot hold a request forever. |

Order inside each pipeline: **Retry → Circuit breaker → Timeout**. Every single try is timed and counted by
the breaker, and the retry stops at once when the breaker is open.

The most important part is deciding **what is worth retrying** (`Resilience\TransientErrors.cs`):

- Service Bus: `ServiceBusException.IsTransient`, timeouts.
- SQLite: error 5 (BUSY) and 6 (LOCKED). **Not** `DbUpdateConcurrencyException`: saving the same stale data again
  can never succeed.
- Message handling: everything **except** `DomainException` (a broken business rule is permanent) and an
  open circuit.

## The three pipelines

Registered by name in `Resilience\ResiliencePipelines.cs`, tuned in `appsettings.json` → `"Resilience"`.

1. **Publishing** — `ServiceBusEventPublisher` (called by the outbox dispatcher) runs `SendMessageAsync` inside it. Resending is safe: the
   `MessageId` is the event id, so topic duplicate detection drops repeats. The Service Bus SDK also retries
   each AMQP call itself, so its own retry is set short (2 tries) in `DependencyInjection.cs`; otherwise the two
   layers would multiply into very long waits.
2. **Database** — decorators (`ResilientOrderRepository`, `ResilientPaymentRepository`,
   `ResilientProductRepository`, `ResilientStockReservationRepository`, `ResilientUnitOfWork`) wrap the real
   SQLite adapters. DI hands the Application the decorator; the decorator calls the real repository. Retrying a
   failed save is safe because EF Core keeps the changes pending until `SaveChanges` succeeds.
3. **Message handling** — each consumer runs the whole use case inside it, with a **new DI scope (new DbContext)
   per try**. In Inventory this is how a concurrency conflict is fixed: the retry re-reads the stock and
   reserves again with fresh numbers.

## What happens to a message that keeps failing

```
message arrives
 ├─ for another subscription (a replay)?          → complete it, not ours
 ├─ wrong subject / bad JSON / missing OrderId?    → dead-letter now (InvalidJson, ...)    never retried
 └─ run use case inside the message pipeline (1 try + 2 in-memory retries)
     ├─ success                                    → complete
     ├─ DomainException                            → dead-letter now (BusinessRuleViolation)
     ├─ circuit open                               → abandon + PAUSE the consumer for BreakDuration
     ├─ DeliveryCount >= MaxDeliveryAttempts (5)   → dead-letter (MaxDeliveryAttemptsExceeded, real error text)
     └─ other failure                              → abandon with "LastError" property → Service Bus redelivers
```

The rules are one small function, `Resilience\MessageFailurePolicy.cs`, with unit tests.

So there are **two retry levels**: fast in-memory retries (seconds) for blips, then Service Bus redelivery
(each delivery again gets the in-memory retries) for longer problems. After 5 deliveries the message is
parked in the dead-letter queue with the real reason, instead of blocking the queue forever.

Why the consumer dead-letters itself at 5 instead of leaving it to Service Bus: the broker's own
`MaxDeliveryCount` (default 10 on a subscription) only writes the reason `MaxDeliveryCountExceeded`. Ours writes
the actual exception. Keep the subscription's `MaxDeliveryCount` higher than `MaxDeliveryAttempts` (10 is fine)
as a safety net.

Why pause the consumer when the circuit opens: if the database is down, every message would fail, be abandoned
and use up its attempts within seconds. Pausing (`StopProcessingAsync`, wait, `StartProcessingAsync`) leaves
the messages safely in the subscription until the downstream has had time to recover.

## Replaying dead letters

Development only (in production these need authentication):

```
GET  /admin/dead-letters?max=20          peek: reason, error, delivery count, body. Removes nothing.
POST /admin/dead-letters/replay?max=10   move messages back for processing
```

Replay sends a copy back to the **topic** with a new `MessageId` (else duplicate detection would drop it) and
`ReplayTarget = <this subscription>`, then removes the original from the dead-letter queue only after the copy
was sent. Because a topic delivers to every subscription, other consumers on the same topic see
`ReplayTarget` belongs to someone else and simply complete it (`Messaging\ReplayRouting.cs`). In Azure you could
also add a SQL filter on each subscription so they never receive it. Replaying is safe because all three
handlers are idempotent (unique `OrderId`, "already paid" check).

Typical flow: the database was down → messages dead-lettered with `MaxDeliveryAttemptsExceeded` → fix the
database → `POST /admin/dead-letters/replay`. Messages dead-lettered for `InvalidJson` or
`BusinessRuleViolation` need a code or data fix first; replaying them unchanged fails the same way.

You can also look at dead letters in the Azure portal (subscription → Service Bus Explorer → Dead-letter).

## The Outbox pattern (reliable publishing)

**The problem.** A use case does two things: save to its own database, and send an event to Service Bus.
These are two different systems, so they cannot share one transaction. Whatever order you pick, a crash or an
outage between the two steps leaves them out of step:

- save, then send: order saved, **event lost** (Payment and Inventory never hear about the order).
- send, then save: event sent for an order that **does not exist**.

Polly retries make this rarer, but they cannot fix it: if Service Bus is down for 10 minutes, or the
process is killed, the retries are gone with it.

**The fix.** Do not send from the use case. Write the event into an `OutboxMessages` table **in the same
database, in the same transaction** as the business data. A database transaction is all-or-nothing, so the
order and its event are either both saved or both not. A background worker then reads the table and sends.

```
PlaceOrderHandler                         SQLite (one transaction)          OutboxDispatcher (every 1 s)
  _publisher.PublishAsync(OrderPlaced) ─► Orders          + row              reads unsent rows, oldest first
  _orders.AddAsync(order)  (SaveChanges)  OutboxMessages  + row  ───────────►  sends via Polly publishing pipeline
                                                                               sets ProcessedOnUtc
```

**The pieces** (each service, folder `Infrastructure\Outbox\`):

| Class | Job |
|---|---|
| `OutboxMessage` | The row: `Id` (= event id = Service Bus MessageId), `EventType`, `Content` (JSON), `OccurredOnUtc`, `ProcessedOnUtc`, `Attempts`, `LastError`. |
| `OutboxEventPublisher` | The `IEventPublisher` the Application now gets. It only adds an `OutboxMessage` to the same DbContext; it never talks to Service Bus. |
| `OutboxDispatcher` | Hosted service. Every `PollInterval` it sends up to `BatchSize` unsent rows through `IOutboxSender`, oldest first. |
| `IOutboxSender` | Implemented by `ServiceBusEventPublisher` (Azure, with the Polly pipeline) and `LoggingEventPublisher` (no connection string). |
| `OutboxMonitor` | Behind `GET /admin/outbox` and `POST /admin/outbox/retry-failed`. |
| Migration `AddOutbox` | Creates the table. It is applied at startup like the others, so your existing `.db` files are upgraded. |

**The one Application change.** `IEventPublisher.PublishAsync` now means "queue this event", and the queue is
committed by the *next save*. So each handler now calls `PublishAsync` **before** it saves
(`PlaceOrderHandler`, `ProcessPaymentHandler`, `ReserveStockHandler`). The "duplicate message, publish the
outcome again" paths in Payment and Inventory now also save, so that queued event is stored. The handlers
still know nothing about tables, EF Core or Service Bus.

**When sending fails**

- Send fails after Polly's retries: `Attempts + 1`, `LastError` saved, and the dispatcher stops this round so
  newer events do not overtake older ones. It tries again on the next poll.
- Publishing circuit is open (Service Bus down): stop and wait, without using up an attempt.
- After `MaxAttempts` (10) failed rounds the row is left alone (the outbox's own "dead letter").
  `GET /admin/outbox` shows it with the error; after fixing the cause, `POST /admin/outbox/retry-failed`.
- Sent rows are deleted after `Retention` (7 days).

**At least once, not exactly once.** If the process dies after sending but before `ProcessedOnUtc` is saved,
the message is sent again on restart. That is safe here: the MessageId is the event id (topic duplicate
detection drops it) and all consumers are idempotent. This is why outbox and idempotent consumers always go
together. The consumer-side twin is the *inbox* pattern (store handled message ids); it is not needed here
because each handler already detects repeats.

**Limits for a study project.** Run one instance per service: two dispatchers polling the same table could
send the same row twice (still harmless, see above). Production systems use row locking, or a library such
as MassTransit or NServiceBus, which ship an outbox ready made.

**Try it.** Run the Order API with a wrong Service Bus connection string (or turn off Wi-Fi), place an order:
you still get `201`, and `GET /admin/outbox` shows `"pending": 1`. Fix the connection and restart: the event is
sent within a second.

## Settings

```json
"Outbox": { "PollInterval": "00:00:01", "BatchSize": 20, "MaxAttempts": 10, "Retention": "7.00:00:00" },
"Resilience": {
  "MaxDeliveryAttempts": 5,
  "Publishing":      { "MaxRetryAttempts": 3, "BaseDelay": "00:00:00.500", "AttemptTimeout": "00:00:10", "BreakDuration": "00:00:30", ... },
  "Database":        { "MaxRetryAttempts": 3, "BaseDelay": "00:00:00.200", "BreakDuration": "00:00:15", ... },
  "MessageHandling": { "MaxRetryAttempts": 2, "BaseDelay": "00:00:01",     "BreakDuration": "00:00:30", ... }
}
```

Each block also has `FailureRatio` (0.5), `SamplingDuration` (30 s) and `MinimumThroughput` (10).
Polly logs every retry and every circuit open/close as a "Resilience event" in the console.
