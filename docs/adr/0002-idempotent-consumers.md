# ADR 0002: Idempotent consumers with an inbox table

**Status:** Accepted

## Context

Kafka and the outbox both deliver at least once, so every consumer will eventually see a duplicate.

## Decision

Each consumer records the message id in `inbox_messages` in the same transaction as its own changes, and skips
any message id it has already recorded. Offsets are committed only after that transaction commits.

## Consequences

- A redelivered `OrderPlaced` can never charge twice; the unique index on `payments.order_id` backs this up.
- Handlers stay plain classes that are easy to unit test without Kafka.
- The inbox grows with traffic and needs the same retention job as the outbox.
