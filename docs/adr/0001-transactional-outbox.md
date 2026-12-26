# ADR 0001: Transactional outbox for every event a service publishes

**Status:** Accepted

## Context

When a service saves a change and then publishes an event, either step can fail on its own. A failed publish
loses the event; a publish followed by a rolled-back transaction announces something that never happened.

## Decision

Each service writes its events to an `outbox_messages` table in the same transaction as the business change.
A background dispatcher publishes pending rows to Kafka in the order they were written and marks them published.

## Consequences

- No lost events and no phantom events, without distributed transactions.
- Delivery is at least once: a crash after publishing but before marking a row means it is sent again.
  Consumers handle that with the inbox (ADR 0002).
- Several replicas can dispatch at once on Postgres, because rows are claimed with `FOR UPDATE SKIP LOCKED`.
- The dispatcher stops at the first failure in a batch, so per-service ordering holds even during broker outages.
- Published rows need a retention job; a production version would delete rows older than a few days.
