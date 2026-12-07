# Sensor Ingestion, Stateful Rule Engine & Alerting

A .NET 8 backend that reads sensor readings from a JSON Lines file, removes duplicate and invalid records,
checks each reading against seed rules (including the stateful `SustainedAbove` operator), raises alerts with a
cooldown, and serves bucketed aggregates of the acceptable readings over HTTP. Re-running the same input is
idempotent.

Planning documents (in Persian): [docs/PRD.md](docs/PRD.md) · [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md)

## Contents

1. [Quick start](#1-quick-start)
2. [Architecture: Clean Architecture + CQRS](#2-architecture-clean-architecture--cqrs)
3. [Technology](#3-technology)
4. [Database: SQLite](#4-database-sqlite)
5. [Data handling](#5-data-handling)
6. [Rule model and evaluation policy](#6-rule-model-and-evaluation-policy)
7. [SustainedAbove](#7-sustainedabove)
8. [Alerting and cooldown](#8-alerting-and-cooldown)
9. [Idempotency](#9-idempotency)
10. [Aggregation API](#10-aggregation-api)
11. [Processing report (real output)](#11-processing-report-real-output)
12. [Trade-offs, limitations and future work](#12-trade-offs-limitations-and-future-work)
13. [AI tool usage disclosure](#13-ai-tool-usage-disclosure)

---

## 1. Quick start

Requires the .NET SDK 8.0.300 or later (including .NET 9 SDK via `latestMajor` roll-forward in `global.json`, with the
.NET 8.0 runtime installed to execute the `net8.0` target). Run every command from the
repository root; relative paths in configuration are resolved from the working directory.

```bash
# Process data/readings.jsonl with data/rules.json into data/sensor-rules.db and print the report
dotnet run --project src/SensorRules.Api -- process

# Run it again: nothing new is stored and nothing is re-evaluated
dotnet run --project src/SensorRules.Api -- process

# Serve the HTTP API (http://localhost:5225 with the launch profile; Swagger UI at /swagger)
dotnet run --project src/SensorRules.Api

# All tests (314)
dotnet test
```

```bash
curl "http://localhost:5225/api/v1/aggregates?deviceId=PUMP-01&metric=temperature&from=2025-06-01T08:00:00Z&to=2025-06-01T08:15:00Z&bucket=5m"
curl "http://localhost:5225/api/v1/alerts"
curl "http://localhost:5225/api/v1/readings?status=unacceptable&limit=5"
```

`process` options (they override `appsettings.json` and environment variables):

| Option | Default | |
|---|---|---|
| `--input <path>` | `data/readings.jsonl` | readings, JSON Lines |
| `--rules <path>` | `data/rules.json` | rule definitions, JSON array |
| `--database <path>` | `data/sensor-rules.db` | SQLite file; created when missing |
| `--cooldown <seconds>` | `300` | alert cooldown |

Exit codes: `0` processed, `1` failed (input or rules unreadable; nothing is stored), `2` invalid command line.
Setting `SensorRules:RunOnStartup=true` also processes the input once when the API starts.

> The supplied input was named `readings.json`, but it is JSON Lines, so it is stored as `data/readings.jsonl`
> (byte-identical).

## 2. Architecture: Clean Architecture + CQRS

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

## 3. Technology

| Choice | Why |
|---|---|
| **.NET 8 (LTS) / .NET 9 SDK, C#** | Targets `net8.0` (LTS) with `latestMajor` SDK roll-forward in `global.json` (compatible with .NET 8 and .NET 9 SDKs). High performance for batch processing, and first-class tooling for both the CLI and the HTTP API from one host. Warnings are errors, and nullable reference types and analyzers are on. |
| **ASP.NET Core Minimal API** | Three read-only GET endpoints don't need controllers. Validation errors use the standard RFC 9110 ProblemDetails format. |
| **One executable for API and CLI** | `SensorRules.Api process` runs the ingestion once and exits; without a command it serves HTTP. Both use the same composition root and configuration, so the two can never be wired differently. |
| **Mediator (source-generated, MIT)** | Implements the CQRS messaging. Handler registration and dispatch are generated at compile time, so there is no runtime reflection, and a message without a handler is a build diagnostic. MediatR was rejected because its recent versions require a commercial licence. |
| **EF Core 8** | Typed queries, transactions and a unit of work out of the box. It is used only inside the repositories. |
| **`System.Text.Json`, streaming read** | The input is read line by line, so memory use does not grow with file size. Each line is parsed separately, so one malformed line is rejected without stopping the file. |
| **Options pattern + `appsettings.json`** | Physical value limits, the alert cooldown and paths are configuration, not code, and are validated at startup. Command-line switches override them. |
| **xUnit + FluentAssertions 6 + WebApplicationFactory** | Unit tests per layer, integration tests on a real SQLite file, and HTTP tests against the real host. FluentAssertions is pinned to 6.x because of its Apache-2.0 licence. |

## 4. Database: SQLite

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

## 5. Data handling

Each line is parsed, validated, then deduplicated. **Invalid data** (physically impossible or malformed) is
rejected before rules run. **Rule violations** are about possible values that break a rule. The two are kept
separate.

| Rejection | Condition |
|---|---|
| `MalformedRecord` | not valid JSON, or not a JSON object |
| `MissingField` | `deviceId`, `metric`, `ts`, `value` or `seq` absent or `null` |
| `InvalidFieldType` | a field has the wrong JSON type, e.g. `"value": "NaN"` |
| `EmptyDeviceId` / `EmptyMetric` | empty or whitespace |
| `InvalidValue` | the number is not finite |
| `InvalidSeq` | `seq` is not a non-negative integer |
| `InvalidTimestamp` | not ISO-8601, or a date that does not exist (`2025-06-31`) |
| `NonUtcTimestamp` | no explicit `Z` or `+00:00`. Rejected rather than guessed. |
| `OutOfPhysicalRange` | outside the metric's limits in `appsettings.json` (sentinels such as `-9999`, `1e6`, negative pressure) |

- **Physical limits are configuration:** `SensorRules:Validation:MetricLimits` (temperature −50..200,
  pressure 0..100, vibration −50..50).
- **Blank lines** are counted and reported separately ("Blank lines skipped"). They are not invalid records.
- **Duplicates** share the key `(deviceId, metric, ts, seq)`, with `ts` compared as a UTC instant. **First wins**
  in file order. This matches the database across runs (insert-if-absent), so re-processing never silently
  replaces a stored value or changes earlier classifications. Duplicates whose value differs are logged as
  warnings and counted separately (8 in the supplied data). The same `(deviceId, metric, ts)` with a different
  `seq` is *not* a duplicate.

## 6. Rule model and evaluation policy

Rules are seed data in `data/rules.json`. **Every rule describes a violation:** `GreaterThan 74` means a
reading above 74 is a problem. This matches `SustainedAbove`, which is also a violation condition.

| Operator | Violated when |
|---|---|
| `GreaterThan` / `GreaterThanOrEqual` | `value > threshold` / `value ≥ threshold` |
| `LessThan` / `LessThanOrEqual` | `value < threshold` / `value ≤ threshold` |
| `Equal` | `|value − threshold| ≤ tolerance` (a default tolerance applies when none is given) |
| `Between` | `min ≤ value ≤ max`, both bounds inclusive |
| `SustainedAbove` | see §7 |

- **Applicability:** a rule applies to a reading when its `metric` matches and its `deviceId` is absent (all
  devices) or matches. Matching is case-sensitive after trimming. Disabled rules are loaded and reported, but not
  evaluated.
- **Classification:** a reading is **unacceptable** if any applicable enabled rule is violated, and the response
  lists every violated rule with a reason, e.g.
  `pressure value 2.883 violates 'Pressure low' (value < 3)`. A reading with no applicable rule is **acceptable**.
- **Invalid rules** (unknown operator, missing or contradictory parameters) are rejected and logged with every
  problem found, and the other rules still load. An unreadable rules file is fatal: the run stores nothing and
  exits with `1`.
- **A rule without an `id`** gets a stable id derived from a hash of its content, so its results are keyed the
  same on every run.

**How to add an operator:**

1. In `SensorRules.Domain/Rules/Operators`, add a class implementing `IReadingOperator` (a check on one value) or
   `ISeriesOperator` (a check on a series ordered by `(ts, seq)`). Implement `Name`, `ValidateDefinition` and
   `DescribeCondition`.
2. Add it to `BuiltInOperators.Create()`.
3. Use its name in `rules.json`. No engine, persistence or API code changes; `ExtensibilityTests` shows this with
   two test-only operators (`Outside`, `SustainedBelow`).

## 7. SustainedAbove

`{ "operator": "SustainedAbove", "threshold": 9.5, "durationSeconds": 60 }`

- **Event time, sort then scan.** Each series `(deviceId, metric)` is sorted by `(ts, seq)` and scanned once.
  The result therefore does not depend on input order, which a property test checks with 50 shuffles.
- **Episode:** starts at the first reading strictly above the threshold. It ends at the first reading back at or
  below it (that reading's `ts` is the episode's `endTs`), or stays **open** at the end of the data.
- **Duration** is measured from the first to the last reading above the threshold. An episode qualifies when the
  duration is at least `durationSeconds`.
- **Every reading of a qualifying episode** is unacceptable, including the early ones, because the condition
  applies to the whole episode. Readings of shorter episodes are not.
- **Gaps** between readings do not end an episode; only a reading at or below the threshold does.
- **Late arrivals** join their series, and the series is re-evaluated from all of its stored readings (§9).

Batch evaluation was chosen over streaming because the input is a finite file. It gives order-independent,
easily tested results, and late readings are handled without special cases. The cost is re-scanning a changed
series, which is linear and small here. A streaming design would need per-series state and watermarks (§12).

## 8. Alerting and cooldown

- **One alert per qualifying episode**, never one per reading. An alert stores `startTs`, `endTs`, `isOpen`, the
  peak value and its time, the number of merged episodes, and `raisedAtTs` (when the duration was first reached).
- **Cooldown** (300 s by default) is grouped by `(rule, deviceId, metric)` and measured in event time from the
  previous alert's **end**. An episode that starts within the cooldown (`start − previous.end ≤ cooldown`) is
  merged into that alert: the end is extended, the peak updated and the episode counted. Measuring from the end
  means a long episode can never be followed by a second alert straight after it. Each merge extends the end, so a
  series that keeps flapping stays one alert.
- **Alert ids are deterministic:** a SHA-256 of rule, series and first episode start. A re-run updates the same
  alert instead of creating a new one.

On the supplied data, 7 qualifying episodes become **4 alerts** (3 episodes merged by cooldown):

| Rule | Series | Start → End (2025-06-01, UTC) | Peak | Episodes |
|---|---|---|---|---|
| R-PRESS-COMP01-SUST | COMP-01 pressure | 08:07:10 → 08:08:20 | 5.289 | 1 |
| R-PRESS-COMP01-SUST | COMP-01 pressure | 08:15:20 → 08:21:50 | 6.037 | 2 |
| R-PRESS-PUMP02-SUST | PUMP-02 pressure | 08:18:30 → 08:31:00 | 11.088 | 1 |
| R-VIB-FAN03-SUST | FAN-03 vibration | 08:25:20 → 08:34:50 | 6.278 | 3 |

## 9. Idempotency

- **Keys:** readings use their natural key `(deviceId, metric, ts, seq)` with a unique index; insert-if-absent.
  Rule results use `(reading, rule)`. Alerts use the deterministic id above.
- **Derived data is replaced per series.** Statuses, rule results and alerts are a pure function of a series'
  stored readings and the rule set. A series is re-evaluated only when this run stored new readings for it, and
  its derived data is replaced as a whole.
- **Rule changes:** a fingerprint of all rules and the cooldown is stored with each run. When it differs from the
  previous run, every stored series is re-evaluated, so results from old and new rules never mix.
- **One transaction per run:** a failure part-way leaves storage unchanged (tested with a repository that fails
  in the middle of a run).

The second run of the same file therefore reports `0 new` readings, 0 series evaluated, and unchanged totals.

## 10. Aggregation API

`GET /api/v1/aggregates?deviceId=&metric=&from=&to=&bucketSeconds=` (or `bucket=300|300s|5m|1h|1d`)

- Only **acceptable** readings are aggregated: count, avg, min and max per bucket.
- The range is half-open, `[from, to)`. Buckets are aligned to `from`: bucket *k* covers
  `[from + k·b, from + (k+1)·b)`, and the last bucket is cut at `to`.
- **Empty buckets are returned** with `count: 0` and `null` statistics, so the response always has every bucket.
- `from` and `to` must be UTC ISO-8601 timestamps, `from < to`, and a request may produce at most 10 000 buckets.
  Invalid input returns `400` ProblemDetails with an error per parameter. An unknown series is not an error; its
  buckets are empty.

Also available: `GET /api/v1/alerts?deviceId=&metric=&ruleId=` and
`GET /api/v1/readings?deviceId=&metric=&status=acceptable|unacceptable&from=&to=&limit=` (limit 1–1000,
default 100). Readings come back with their violations and reasons.

```json
{"deviceId":"PUMP-01","metric":"temperature","from":"2025-06-01T08:00:00Z","to":"2025-06-01T08:15:00Z","bucketSeconds":300,
 "buckets":[{"bucketStart":"2025-06-01T08:00:00Z","count":30,"avg":68.8275,"min":67.808,"max":70.112},
            {"bucketStart":"2025-06-01T08:05:00Z","count":30,"avg":68.5234,"min":67.508,"max":69.825},
            {"bucketStart":"2025-06-01T08:10:00Z","count":30,"avg":68.2167,"min":67.654,"max":68.81}]}
```

## 11. Processing report (real output)

The first run of `process` on the supplied files:

```
 Processing report  run d4ea4871-5c29-4e1b-9d15-df7b194f29bf
 Source: data/readings.jsonl

Input
  Total lines read ............................ 2150
  Parsed readings ............................. 2149
  Invalid records rejected .................... 12
    MissingField .............................. 4
    OutOfPhysicalRange ........................ 3
    EmptyDeviceId ............................. 1
    InvalidFieldType .......................... 1
    InvalidTimestamp .......................... 1
    MalformedRecord ........................... 1
    NonUtcTimestamp ........................... 1
  Duplicates removed .......................... 38
    with a conflicting value (first kept) ..... 8
  Stored readings ............................. 2100 new
    already stored by an earlier run .......... 0

Rules
  Rules loaded ................................ 11 (10 enabled, 1 disabled)
  Rules rejected .............................. 0

Evaluation (this run)
  Series evaluated ............................ 10
  Rule evaluations performed .................. 4619
  Acceptable readings ......................... 1904
  Unacceptable readings ....................... 196
  Rule violations ............................. 202
  Sustained episodes .......................... 10 (7 long enough to violate)

Alerts (this run)
  Alerts generated ............................ 4
    episodes merged by cooldown ............... 3
  Alerts updated .............................. 0
  Alerts removed .............................. 0

Storage totals
  Readings .................................... 2100 (1904 acceptable, 196 unacceptable)
  Alerts ...................................... 4
```

These numbers were also checked against an independent Python implementation of the same rules. The supplied-data
tests assert them, including violations per rule (`R-PRESS-PUMP02-SUST` 75, `R-VIB-FAN03-SUST` 53,
`R-PRESS-COMP01-SUST` 39, `R-TEMP-HIGH` 11, `R-PRESS-DEADBAND` 7, `R-PRESS-LOW` 7, `R-VIB-CRIT` 7,
`R-TEMP-COLD` 3; `R-OVERHEAT-PUMP01` and `R-VIB-ZERO` 0; `R-COMP-PRESS-DISABLED` is disabled).

## 12. Trade-offs, limitations and future work

- **Batch, not streaming.** Correct and order-independent for files. A continuous feed would need per-series
  state, watermarks for late data, and a bound on how far back a late reading may reopen an episode.
- **Re-evaluation cost.** A changed series is re-scanned in full, and a rule change re-evaluates everything. That
  is fine at this size; at scale, re-evaluate from a checkpoint before the earliest new reading.
- **Gaps never end an episode.** A sensor that goes silent while above the threshold keeps the episode going. An
  optional `maxGapSeconds` per rule would be a small extension of `ConditionRuns`.
- **SQLite and a single process.** One writer at a time, which suits a CLI batch. A server deployment would move
  to PostgreSQL (the repositories are the only code that changes) and to migrations.
- **No authentication or paging cursors** on the read API (only `limit`); out of scope for the task.
- **No pipeline behaviours.** Logging and validation are done in the handlers directly. If more messages
  appear, cross-cutting concerns could move into Mediator pipeline behaviours.

## 13. AI tool usage disclosure

This project was built with an AI coding assistant, **Claude Code (Anthropic, Claude Opus model)**, working in my
repository under my direction.

- **What the AI did:** profiled the supplied data and drafted the PRD and implementation plan. It wrote most of
  the production code, the tests, the Python cross-check scripts (kept outside the repository) and this README.
  It ran the builds, tests and end-to-end checks, and made the commits phase by phase.
- **What I did:** provided the task and data, reviewed the plan, and approved each phase before work continued.
  Where the task was open (for example whether rules describe violations, or measuring the cooldown from `endTs`),
  the AI proposed a default with its reasoning in the PRD, and I accepted it. I asked for the restructure into
  CQRS: repositories in the domain, response objects from the Application layer and a 300-line class limit.
  I also directed the later changes: using packages where they shorten the code (Mediator), moving
  computed-property logic into methods, the README's scope, and the commit message style.
- **How correctness was checked:** the processing numbers were cross-checked against an independent Python
  implementation. The tests cover boundaries, idempotency, late arrivals, input order and architecture rules.
  The CLI and HTTP API were exercised end to end.
