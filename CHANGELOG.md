# Changelog

All notable changes to this project are written down here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow [Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-12-26

### Added
- Orders API and Payments worker on .NET 8 that talk only through Kafka.
- Transactional outbox with a dispatcher that keeps order during outages and scales with `FOR UPDATE SKIP LOCKED`.
- Idempotent inbox per consumer, with offsets committed after the handler's transaction.
- W3C trace context carried through the outbox and Kafka headers, exported to Jaeger with OpenTelemetry.
- Bicep for Azure Container Apps, Event Hubs and Postgres Flexible Server.
- xUnit tests on SQLite, local stack, and ADRs 0001 to 0003.

### Changed
- The Orders API returns order status as text (`"Paid"`) instead of a number.

[1.0.0]: https://github.com/amarmanthena/dotnet-outbox-orders/releases/tag/v1.0.0
