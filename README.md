# dotnet-outbox-orders

[![ci](https://github.com/amarmanthena/dotnet-outbox-orders/actions/workflows/ci.yml/badge.svg)](https://github.com/amarmanthena/dotnet-outbox-orders/actions/workflows/ci.yml)
[![release](https://img.shields.io/github/v/release/amarmanthena/dotnet-outbox-orders)](https://github.com/amarmanthena/dotnet-outbox-orders/releases)
[![license: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Two .NET 8 services that talk only through Kafka and never lose or duplicate an event, using the
transactional outbox on the way out and an idempotent inbox on the way in.

```mermaid
sequenceDiagram
    participant C as Client
    participant O as Orders API
    participant ODB as orders DB
    participant K as Kafka
    participant P as Payments worker
    participant PDB as payments DB

    C->>O: POST /orders
    O->>ODB: INSERT order + outbox row (one transaction)
    O-->>C: 201 Created
    O->>K: dispatcher publishes OrderPlaced
    K->>P: OrderPlaced
    P->>PDB: INSERT inbox + payment + outbox row (one transaction)
    P->>K: dispatcher publishes PaymentCompleted
    K->>O: PaymentCompleted
    O->>ODB: mark order Paid + inbox row
```

> **See it as part of a whole system:** the [end-to-end demo](https://github.com/amarmanthena/cdc-order-pipeline/tree/main/e2e)
> runs these services with a legacy SQL Server, change data capture and dbt, all in one `docker compose`.

## Why this exists

"Save to the database, then publish to Kafka" looks fine until a pod restarts between the two steps. This repo is
a compact, tested reference for doing it properly, written the way I'd want a team to build it: small shared
building blocks, handlers that are easy to test, traces that follow a request across services, and the decisions
written down.

## What it shows

| Concern | How it's handled |
|---|---|
| Lost or phantom events | Outbox row written in the same transaction as the business change |
| Duplicate delivery | Inbox table per consumer, offsets committed only after the handler's transaction |
| Ordering during outages | Dispatcher stops at the first failed publish and resumes from it |
| Scaling the dispatcher | `FOR UPDATE SKIP LOCKED` on Postgres lets replicas share the outbox |
| Tracing across Kafka | W3C `traceparent` saved with the outbox row and sent as a Kafka header; OpenTelemetry to Jaeger |
| Contract evolution | Versioned topics, additive-only payloads ([ADR 0003](docs/adr/0003-versioned-topics.md)) |
| Cloud deployment | Bicep for Azure Container Apps, Event Hubs (Kafka endpoint) and Postgres Flexible Server |

## Run it

Requires Docker.

```bash
docker compose up -d --build
curl -s -X POST localhost:8080/orders -H 'content-type: application/json' \
  -d '{"customerId":"cust-42","amount":129.99,"currency":"USD"}'
curl -s localhost:8080/orders          # status moves from Placed to Paid within a second or two
```

Open Jaeger at http://localhost:16686 to see one trace that spans the HTTP request, both Kafka hops and both services.

## Test it

```bash
dotnet test
```

The tests run against in-memory SQLite and a fake publisher, so they need no Docker. They cover atomic writes,
rejected orders writing nothing, in-order publishing, recovery after a failed publish, and duplicate delivery to
both consumers.

## Repo layout

```
src/BuildingBlocks.Messaging   outbox, inbox, dispatcher, Kafka publisher and consumer host, contracts
src/Orders.Api                 minimal API, order aggregate, PaymentCompleted handler
src/Payments.Worker            OrderPlaced handler that captures a simulated payment
tests/OutboxOrders.Tests       xUnit tests
infra/main.bicep               Azure deployment
docs/adr/                      architecture decision records
```

## Decisions

- [ADR 0001: Transactional outbox](docs/adr/0001-transactional-outbox.md)
- [ADR 0002: Idempotent consumers with an inbox](docs/adr/0002-idempotent-consumers.md)
- [ADR 0003: Versioned topics and additive contracts](docs/adr/0003-versioned-topics.md)

## What I'd add for production

- EF Core migrations applied in the release pipeline instead of `EnsureCreated`
- Dead-letter topic after a set number of failed attempts, with an alert
- Retention job for published outbox rows and old inbox rows
- Managed identity for Event Hubs and Postgres instead of connection strings
- Schema registry with compatibility checks in CI
