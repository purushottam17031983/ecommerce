# Microservices study (.NET 8, Clean Architecture, Azure Service Bus)

Three small services that talk to each other only through events on Azure Service Bus. Each one owns its own
SQLite database. They all live in one solution, `Microservices.sln`.

## Folder layout

```
C:\Puru\Study\Microservices\2026\
  Microservices.sln           One solution. Solution folders: OrderService, PaymentService, InventoryService
  .config\dotnet-tools.json   dotnet-ef (shared by all services)
  docker-compose.yml          Elasticsearch + Kibana for logs (see MONITORING.md)
  docker-compose.registry.yml Local container registry for the service images (see below)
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

## Container images and the local registry

Each service has a `Dockerfile`. When Jenkins builds `main` and the tests pass, it builds the three images and pushes
them to a registry on this PC, tagged with the short git commit and `latest`. Pull requests never push images.

```powershell
docker compose -f docker-compose.registry.yml up -d              # start the registry (once; it restarts with Docker)
curl.exe http://localhost:5000/v2/_catalog                       # list the images
curl.exe http://localhost:5000/v2/order-service/tags/list        # list the tags of one image

# run one image; inside a container "localhost" is the container itself, so Elasticsearch needs another host name
docker run --rm -p 5080:8080 -e Elasticsearch__Url=http://host.docker.internal:9200 localhost:5000/order-service:latest
```

The registry has no login and listens on `127.0.0.1` only, so no other machine can use it. Docker Desktop must be
running when Jenkins builds `main`, otherwise the image stages fail.

## Deploying to Kubernetes

After pushing the images, the same Jenkins build of `main` deploys them to the Kubernetes cluster of Docker Desktop.
`k8s\deploy.ps1` applies the files in `k8s\` with the tag of that build, waits until the three services run and
checks `/health/ready` on each. If one does not start, the build fails and its log shows why.

**Once, before the first deploy:** Jenkins runs under its own Windows account, so give it the cluster login.

```powershell
kubectl config view --raw --minify --context docker-desktop | Out-File -Encoding ascii $env:TEMP\jenkins-kubeconfig
```

In Jenkins: **Manage Jenkins > Credentials > System > Global credentials > Add Credentials**, kind **Secret file**,
choose that file, ID `kubeconfig`. Then delete the file; it is an administrator login for the cluster, so never commit
it. After "Reset Kubernetes Cluster" in Docker Desktop, repeat this and replace the file in the credential.

```powershell
kubectl -n ecommerce get pods                                    # what is running
kubectl -n ecommerce logs deployment/order-service               # logs of one service
kubectl -n ecommerce port-forward service/order-service 5080:80  # open it on http://localhost:5080 until Ctrl+C
kubectl -n ecommerce rollout undo deployment/order-service       # back to the previous image
powershell -ExecutionPolicy Bypass -File k8s\deploy.ps1 -Tag latest   # deploy by hand
kubectl delete namespace ecommerce                               # remove everything, including the databases
```

Without a Service Bus connection string the services run, but only log their events. To connect them, create the
secret and restart the pods:

```powershell
kubectl -n ecommerce create secret generic service-bus --from-literal=ServiceBus__ConnectionString="<connection string>"
kubectl -n ecommerce rollout restart deployment
```
