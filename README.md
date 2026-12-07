# Sensor Ingestion, Stateful Rule Engine & Alerting — Architecture, Technology and Database Decisions

## 1. Architecture: Clean Architecture + CQRS

```
src/
  SensorRules.Domain/          entities, value objects, repository interfaces, domain logic
  SensorRules.Application/     commands, queries, their handlers, application services, response objects
  SensorRules.Infrastructure/  repository implementations (EF Core + SQLite), file readers
  SensorRules.Api/             HTTP endpoints and the `process` CLI command
```

**Dependency rule:** `Api → Application + Infrastructure`, `Infrastructure → Application → Domain`. The Domain
has no package references at all.

| Layer | Responsibility |
|---|---|
| **Domain** | Entities (`SensorReading`, `Rule`, `RuleEvaluation`, `Alert`, `ProcessingRun`), value objects, and repository interfaces (`IReadingRepository`, `IAlertRepository`, …, `IUnitOfWork`). Also holds the business logic: validation, deduplication, rule operators, `SustainedAbove`, the alert cooldown, and bucket aggregation. |
| **Application** | One command (`ProcessReadings`) and three queries (`GetAggregates`, `GetAlerts`, `GetReadings`), each with exactly one handler and its own response objects. The services (`IngestionService`, `RuleSetService`, `ReadingProcessingService`) work only through the domain repositories. |
| **Infrastructure** | Implements the repositories, and the services that talk to the outside world (reading the JSONL and JSON files). |
| **Api** | Turns HTTP requests or command-line arguments into a command or query, sends it, and maps the result to `200`/`400` or an exit code. It has no logic or response types of its own. |

**Why this architecture**

- **The domain carries the value.** The hard parts of the task are pure logic: stateful `SustainedAbove`, the
  cooldown, deduplication and classification. Keeping them in a layer with no framework or database dependency
  means they are tested with plain unit tests (172 of them), quickly and in isolation.
- **CQRS fits the problem.** The write side is a batch command that ingests a file and re-evaluates the affected
  series. The read side is three queries that only read stored results. Separating them keeps every handler small
  and single-purpose. Each request has one place where it is validated and answered.
- **Repository interfaces in the domain.** The domain says what it needs to store and read; Infrastructure
  decides how. Swapping SQLite for another database changes only the repository implementations.
- **Persistence models are separate from entities.** EF rows (`ReadingRow`, `AlertRow`, …) carry storage
  details (UTC ticks, surrogate keys, indexes). Repositories map them to domain entities, so the domain stays
  persistence-ignorant.
- **Extensible rules.** A new rule operator is one class plus one line of registration. The engine, storage and
  API do not change (Open/Closed).
- **Enforced by tests.** Architecture tests fail the build if:
  - a layer references a layer it must not;
  - a repository interface lives outside `Domain.Repositories` or has other than one implementation, in
    Infrastructure;
  - a command or query has other than exactly one handler;
  - the Api uses Domain or Infrastructure types, or declares its own response types;
  - a source file grows beyond 300 lines.

## 2. Technology

| Choice | Why |
|---|---|
| **.NET 8 (LTS), C#** | Long-term support, high performance for batch processing, and first-class tooling for both the CLI and the HTTP API from one host. The SDK is pinned in `global.json`. Warnings are errors, and nullable reference types and analyzers are on. |
| **ASP.NET Core Minimal API** | Three read-only GET endpoints don't need controllers. Validation errors use the standard RFC 9110 ProblemDetails format. |
| **One executable for API and CLI** | `SensorRules.Api process` runs the ingestion once and exits; without a command it serves HTTP. Both use the same composition root and configuration, so the two can never be wired differently. |
| **Mediator (source-generated, MIT)** | Implements the CQRS messaging. Handler registration and dispatch are generated at compile time, so there is no runtime reflection, and a message without a handler is a build diagnostic. MediatR was rejected because its recent versions require a commercial licence. |
| **EF Core 8** | Typed queries, transactions and a unit of work out of the box. It is used only inside the repositories. |
| **`System.Text.Json`, streaming read** | The input is read line by line, so memory use does not grow with file size. Each line is parsed separately, so one malformed line is rejected without stopping the file. |
| **Options pattern + `appsettings.json`** | Physical value limits, the alert cooldown and paths are configuration, not code, and are validated at startup. Command-line switches override them. |
| **xUnit + FluentAssertions 6 + WebApplicationFactory** | Unit tests per layer, integration tests on a real SQLite file, and HTTP tests against the real host. FluentAssertions is pinned to 6.x because of its Apache-2.0 licence. |

## 3. Database: SQLite

**Why SQLite**

- **Zero setup.** A single file, created on first run. A reviewer runs everything with one command; no server,
  container or credentials are needed.
- **Real guarantees.** It is still a transactional database with unique indexes, and that is what idempotency
  needs:
  - readings are inserted only if their natural key `(deviceId, metric, ts, seq)` is new;
  - one run is one transaction, so a failure part-way leaves storage unchanged;
  - re-processing the same file stores nothing new.
- **Matches the workload.** The data is a single-writer batch plus light read queries, and it fits SQLite
  comfortably.

**Schema decisions**

- **Tables:** `Readings`, `RuleEvaluations`, `Alerts` and `ProcessingRuns`.
- **Indexes:** a composite index `(DeviceId, Metric, Status, TsTicks)` serves the aggregation query directly.
- **Timestamps as UTC ticks** (`long`). SQLite has no native date type, and the EF provider cannot reliably order
  or compare `DateTimeOffset`. Integers sort and range-filter correctly.
- **Alert ids are deterministic** (a SHA-256 of rule, series and episode start), so a re-run updates an alert
  instead of duplicating it.
- **`EnsureCreated` instead of migrations.** The schema has no deployed versions yet, so migrations would add
  files without adding value. They are the first step before a real deployment.

**When to change it:** with several concurrent writers or a continuous sensor feed, move to **PostgreSQL**.
Because storage is behind the domain repository interfaces, only the Infrastructure layer would change.
