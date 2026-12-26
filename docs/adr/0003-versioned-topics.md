# ADR 0003: Versioned topic names and additive-only contracts

**Status:** Accepted

## Context

Several teams will consume these events, and they deploy on their own schedules.

## Decision

Topic names carry a version (`orders.order-placed.v1`). Within a version, contracts only gain optional fields.
A breaking change ships as a new topic, and the producer writes both versions until consumers have moved.

## Consequences

- Producers and consumers can deploy independently.
- Migrations need a short dual-publish period and an owner who tracks consumer adoption.
- A schema registry with compatibility checks in CI would enforce this automatically; it's the next step.
