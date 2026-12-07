# Sensor Ingestion, Stateful Rule Engine & Alerting

Backend technical task: ingest sensor readings from a JSONL file, clean duplicate and invalid records,
evaluate readings against seed rules (including the stateful `SustainedAbove` operator), raise
cooldown-deduplicated alerts, and expose bucketed aggregates of acceptable readings over HTTP.

> 🚧 Work in progress — the full README (design decisions, trade-offs, AI usage disclosure) lands with the final phase.
> Planning documents: [docs/PRD.md](docs/PRD.md) · [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md)

## Prerequisites

- .NET SDK 8.0.300 or later 8.0.x (pinned in `global.json`)

## Build & test

```bash
dotnet build
dotnet test
```

## Repository layout

```
src/
  SensorRules.Domain/          domain model and rules — no external dependencies
  SensorRules.Application/     use cases and ports
  SensorRules.Infrastructure/  file sources and persistence adapters
  SensorRules.Api/             host: CLI processing command + HTTP API
tests/                         one test project per layer
data/                          readings.jsonl (as supplied) and rules.json seed data
docs/                          PRD and implementation plan
```

> Note: the supplied input was named `readings.json`; it is JSON Lines, so it is stored as
> `data/readings.jsonl` (byte-identical).
