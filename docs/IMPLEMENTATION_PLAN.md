# برنامه‌ی پیاده‌سازی — Sensor Ingestion, Stateful Rule Engine & Alerting

| | |
|---|---|
| **مبنا** | [PRD.md](PRD.md) v0.1 + سند Technical Task (PDF) |
| **بودجه‌ی زمانی** | ۲ روز کاری (حدود ۱۶ ساعت) + بافر |
| **محیط** | .NET SDK 8.0.300 موجود است → `net8.0` (Q9 بسته شد) · git 2.35 · Docker 20.10 |
| **ارزیابی امکان‌پذیری** | با کنار گذاشتن موارد «Could» در ۲ روز جا می‌شود. نیازی به اعلام «بیش از ۲ روز» (PDF §3) نیست |


> **به‌روزرسانی پس از پیاده‌سازی:** ساختار لایه‌ها بعداً به **CQRS** تغییر کرد: entityها و interfaceهای repository در Domain،
> پیاده‌سازی repositoryها و سرویس‌های خارجی در Infrastructure، command/query handlerها و سرویس‌ها در Application، و Api فقط
> dispatcher را صدا می‌زند. نام‌های این سند (مثل `ProcessReadingsHandler` و portها) مربوط به طرح اولیه‌اند؛ ساختار فعلی در
> بخش ۲ README آمده است.

---

## ۰. نقشه‌ی ردیابی: PDF → PRD → فاز

| PDF | الزام | PRD | فاز |
|---|---|---|---|
| §4 / §5-1 | Ingestion از JSONL | 5.1 | P1 |
| §4 | Invalid records بدون crash | 5.2 | P1 |
| §4 | Duplicate policy | 5.3 | P1 |
| §5-3 / §6 | Rules as seed data و مدل قانون | 5.4 | P2 |
| §6 | ۶ عملگر stateless و Extensibility | 5.5 | P2 |
| §4 / §6 | SustainedAbove و out-of-order | 5.6 | P3 |
| §5-4 / §5-6 / §6 | Classification و لیست‌های acceptable/unacceptable | 5.7 | P3 |
| §5-5 / §7 | Alerts و Cooldown | 5.8 | P4 |
| §5-2 | Storage | NFR-9 | P5 |
| §5-8 / §7 | Idempotent re-run با تست | 5.9 | P5 |
| §5-9 / §9 | Processing report و logging | 5.11 | P6 |
| §5-7 / §8 | Aggregation API | 5.10 | P7 |
| §5-10 | Tests | 8 | در همه‌ی فازها و P8 |
| §5-11 / §12 | README، AI disclosure و commit history | — | P9 و همه‌ی فازها |

---

## ۱. دروازه‌ی تصمیم (پیش از P2)

این موارد در PRD باز ماندند. برای هر کدام یک **پیش‌فرض** گذاشته‌ام و آن را در **یک نقطه‌ی کد** متمرکز کرده‌ام تا اگر `rules.json` واقعی چیز دیگری گفت، تغییرش ارزان باشد.

| # | پیش‌فرض اجرایی | نقطه‌ی تمرکز در کد |
|---|---|---|
| Q1 | تا رسیدن فایل واقعی، از `data/rules.json` **نمونه** (§۷ همین سند) استفاده می‌شود | `data/rules.json` |
| Q2 | sentinel و مقدار غیرفیزیکی → `OUT_OF_PHYSICAL_RANGE` | `appsettings.json → Validation:MetricLimits` |
| Q3 | **قانون = شرط تخلف** ⚠️ | متد `IsViolated` در هر operator |
| Q4 | قانون نامعتبر skip و Error log می‌شود | `RuleSetLoader` |
| Q7 | خوانش‌های qualifying episode → unacceptable | `SustainedAboveOperator` |
| Q8 | cooldown از `endTs` هشدار قبلی سنجیده می‌شود | `AlertCooldownPolicy` |

> ⚠️ **نکته‌ی جدید درباره‌ی Q3:** عملگر `Between` در عرف معمولاً «**بازه‌ی مجاز**» را تعریف می‌کند، مثلاً «فشار باید بین 2 و 12 باشد». این برداشتِ «شرط سلامت» را برای عملگرهای stateless تقویت می‌کند. در حالی که `SustainedAbove` صراحتاً «شرط تخلف» است. ممکن است مدل واقعی **ترکیبی** باشد. به همین دلیل:
> - هر operator خودش `IsViolated(...)` را پیاده می‌کند و جایی برای وارونه کردن سراسری وجود ندارد.
> - تست‌های operatorها جدول‌محور (`[Theory]`) نوشته می‌شوند تا تغییر semantics فقط جدول داده را عوض کند.
> - **به‌محض رسیدن `rules.json`** (دیرتر از پایان P2 نشود) این تصمیم قفل و در README ثبت می‌شود.

---

## ۲. ساختار Solution

```
sensor-rule-engine/
├─ global.json                      # sdk 8.0.300, rollForward: latestFeature
├─ Directory.Build.props            # net8.0, Nullable, ImplicitUsings, TreatWarningsAsErrors, LangVersion latest
├─ .editorconfig  .gitignore  README.md
├─ data/
│  ├─ readings.jsonl                # همان readings.json تحویلی (تغییر نام به پسوند درست)
│  └─ rules.json
├─ docs/  PRD.md  IMPLEMENTATION_PLAN.md
├─ src/
│  ├─ SensorRules.Domain/           # بدون هیچ PackageReference
│  ├─ SensorRules.Application/      # → Domain ; Microsoft.Extensions.Logging.Abstractions
│  ├─ SensorRules.Infrastructure/   # → Application ; EF Core Sqlite 8.0.x
│  └─ SensorRules.Api/              # → Application, Infrastructure ; Host + CLI + Minimal API
└─ tests/
   ├─ SensorRules.Domain.Tests/         # xUnit + FluentAssertions 6.12 (Apache-2.0)
   ├─ SensorRules.Application.Tests/    # use-case + idempotency روی SQLite واقعی
   └─ SensorRules.Api.Tests/            # WebApplicationFactory
```

**قانون وابستگی:** `Api → Infrastructure → Application → Domain`. این قانون با یک تست معماری ساده بررسی می‌شود: reflection روی assembly references برای اطمینان از اینکه Domain به چیزی ارجاع نمی‌دهد. NetArchTest اضافه نمی‌شود تا وابستگی کم بماند.

---

## ۳. مدل دامنه (طرح کلاس‌ها)

### Domain

```csharp
// Readings
readonly record struct SeriesKey(string DeviceId, string Metric);
readonly record struct ReadingKey(string DeviceId, string Metric, DateTimeOffset Ts, long Seq)
    { SeriesKey Series => new(DeviceId, Metric); }
sealed record SensorReading(ReadingKey Key, double Value, int SourceLine);
sealed record RawLine(int LineNumber, string Text);

enum RejectionReason { MalformedJson, MissingField, EmptyDeviceId, EmptyMetric, InvalidValueType,
                       NonFiniteValue, InvalidSeq, InvalidTimestamp, NonUtcTimestamp, OutOfPhysicalRange }
sealed record Rejection(int LineNumber, RejectionReason Reason, string Detail);

static class ReadingParser      { ParseOutcome Parse(RawLine line); }             // JSON → reading | rejection
sealed class ReadingValidator   { Rejection? Validate(SensorReading r); }         // MetricLimits تزریق‌شده
sealed class Deduplicator       { bool TryAccept(SensorReading r, out DuplicateInfo? dup); } // first-wins + conflict

// Rules
readonly record struct RuleId(string Value);
sealed record RuleParameters(double? Threshold, double? Min, double? Max, int? DurationSeconds, double? Tolerance);
sealed record Rule(RuleId Id, string Name, bool Enabled, string Metric, string? DeviceId,
                   string Operator, RuleParameters Parameters)
    { bool AppliesTo(SeriesKey s); }      // enabled && metric match && (deviceId null || equal)

interface IRuleOperator   { string Name { get; } IReadOnlyList<string> ValidateDefinition(Rule rule); }
interface IReadingOperator : IRuleOperator { Violation? Evaluate(Rule rule, SensorReading reading); }
interface ISeriesOperator  : IRuleOperator { SeriesEvaluation Evaluate(Rule rule, IReadOnlyList<SensorReading> orderedSeries); }

sealed record Violation(RuleId RuleId, string RuleName, string Operator, double ActualValue, string Reason);
sealed record SeriesEvaluation(IReadOnlyDictionary<ReadingKey, Violation> Violations,
                               IReadOnlyList<SustainedEpisode> Episodes);

abstract class ComparisonOperator : IReadingOperator  // GreaterThan, ≥, <, ≤, Equal (tolerance)
sealed class BetweenOperator : IReadingOperator
sealed class SustainedAboveOperator : ISeriesOperator  // از SustainedEpisodeDetector استفاده می‌کند
sealed class OperatorRegistry { bool TryGet(string name, out IRuleOperator op); }  // از IEnumerable<IRuleOperator>

// Evaluation
sealed record SustainedEpisode(RuleId RuleId, SeriesKey Series, DateTimeOffset StartTs, DateTimeOffset EndTs,
                               DateTimeOffset LastAboveTs, bool IsOpen, double Peak, DateTimeOffset PeakTs,
                               int ReadingCount, bool Qualifies);
static class SustainedEpisodeDetector { IReadOnlyList<SustainedEpisode> Detect(...); }  // scan خطی روی سری مرتب

enum ReadingStatus { Acceptable, Unacceptable }
sealed record RuleEvaluation(ReadingKey Reading, RuleId RuleId, bool Violated, string? Reason);
sealed record ClassifiedReading(SensorReading Reading, ReadingStatus Status, IReadOnlyList<Violation> Violations);

sealed class RuleEngine   // ورودی: rules + یک سری کامل؛ خروجی: evaluations, classified readings, episodes
    { SeriesResult EvaluateSeries(SeriesKey key, IReadOnlyList<SensorReading> readings, RuleSet rules); }

// Alerts
sealed record Alert(AlertId Id, RuleId RuleId, SeriesKey Series, DateTimeOffset StartTs, DateTimeOffset EndTs,
                    bool IsOpen, double Peak, DateTimeOffset PeakTs, int EpisodeCount, DateTimeOffset RaisedAtEventTs);
readonly record struct AlertId(string Value) { static AlertId From(RuleId, SeriesKey, DateTimeOffset startTs); } // SHA-256
sealed class AlertCooldownPolicy(TimeSpan cooldown) { IReadOnlyList<Alert> BuildAlerts(IEnumerable<SustainedEpisode>); }

// Aggregation
sealed record AggregationWindow(DateTimeOffset From, DateTimeOffset To, TimeSpan Bucket);  // اعتبارسنجی داخلی
sealed record BucketAggregate(DateTimeOffset BucketStart, int Count, double? Avg, double? Min, double? Max);
static class BucketAggregator { IReadOnlyList<BucketAggregate> Aggregate(IEnumerable<(DateTimeOffset Ts,double V)>, AggregationWindow); }
```

### Application

```csharp
// Ports
interface IReadingSource   { IAsyncEnumerable<RawLine> ReadLinesAsync(CancellationToken ct); }
interface IRuleSource      { Task<IReadOnlyList<RuleDefinition>> LoadAsync(CancellationToken ct); }  // DTO خام
interface IReadingStore    { Task<IReadOnlySet<ReadingKey>> FindExistingAsync(IEnumerable<ReadingKey>, ct);
                             Task AddAsync(IEnumerable<SensorReading>, ct);
                             Task<IReadOnlyList<SensorReading>> GetSeriesAsync(SeriesKey, ct);
                             Task<IReadOnlyList<SeriesKey>> GetAllSeriesAsync(ct);
                             Task SetStatusesAsync(IEnumerable<ClassifiedReading>, ct);
                             Task<IReadOnlyList<(DateTimeOffset, double)>> GetAcceptableAsync(SeriesKey, from, to, ct); }
interface IEvaluationStore { Task ReplaceForSeriesAsync(SeriesKey, IEnumerable<RuleEvaluation>, ct); }
interface IAlertStore      { Task<AlertWriteStats> ReplaceForSeriesAsync(SeriesKey, IEnumerable<Alert>, ct);
                             Task<IReadOnlyList<Alert>> QueryAsync(...); }
interface IProcessingRunStore { Task<string?> GetLastRulesetHashAsync(ct); Task SaveAsync(ProcessingRun, ct); }
interface IUnitOfWork      { Task<ITransaction> BeginAsync(ct); }

// Use cases
sealed class RuleSetLoader            // DTO → Rule + اعتبارسنجی با OperatorRegistry → RuleSet + rejected
sealed class ProcessReadingsHandler   // ارکستراسیون کامل (§۴)
sealed class ProcessingReport         // شمارنده‌ها + invariants
sealed class ProcessingReportFormatter
sealed class GetAggregatesHandler     // اعتبارسنجی درخواست → store → BucketAggregator
```

### Infrastructure

- `JsonlFileReadingSource`: `StreamReader.ReadLineAsync` و شمارش خط.
- `JsonFileRuleSource`: `System.Text.Json` با `JsonStringEnumConverter` و نام‌گذاری camelCase.
- `SensorRulesDbContext`:
  - `DateTimeOffset` به‌صورت **long (UTC ticks)** ذخیره می‌شود، چون SQLite روی `DateTimeOffset` ORDER BY و مقایسه را درست انجام نمی‌دهد.
  - `ValueConverter`ها برای `RuleId` و `AlertId`.
- `EfReadingStore`، `EfEvaluationStore`، `EfAlertStore` و `EfProcessingRunStore`.
- `DatabaseInitializer`: `EnsureCreated` یا Migration. **تصمیم:** `Migrations` و `MigrateAsync()`، که حرفه‌ای‌تر است و هزینه‌اش کم.

**طرح جداول**

| جدول | کلید | ستون‌های اصلی |
|---|---|---|
| `Readings` | PK `(DeviceId, Metric, TsTicks, Seq)` | `Value`, `Status`, `SourceLine`, `FirstSeenRunId` · index `(DeviceId, Metric, Status, TsTicks)` برای aggregation |
| `RuleEvaluations` | PK `(DeviceId, Metric, TsTicks, Seq, RuleId)` | `Violated`, `Reason` |
| `Alerts` | PK `AlertId` | `RuleId`, `DeviceId`, `Metric`, `StartTicks`, `EndTicks`, `IsOpen`, `Peak`, `PeakTicks`, `EpisodeCount` |
| `ProcessingRuns` | PK `RunId` | `StartedAt`, `InputFileSha256`, `RulesetHash`, `ReportJson` |

---

## ۴. الگوریتم پردازش (ProcessReadingsHandler)

```
1. rules ← RuleSetLoader.Load()                        → loaded / enabled / disabled / rejected
2. rulesetHash ← SHA-256(canonical JSON of enabled rules)
3. foreach line in source:                              (streaming)
       totalLines++
       parse → reject? (log Warning + count) : parsed++
       validate → reject? (log Warning + count)
       dedup in-run (HashSet<ReadingKey> + Dictionary for conflict check) → dup? (count, conflict? Warning)
       batch.Add(reading)
4. existing ← store.FindExisting(batch keys)            → «already stored» = duplicate across runs
   newReadings ← batch − existing ; store.Add(newReadings)
5. affectedSeries ← series(newReadings)
   if rulesetHash ≠ lastRun.rulesetHash → affectedSeries ← ALL series   (تغییر قوانین = بازمحاسبه‌ی کامل)
6. foreach series in affectedSeries:                    (درون یک transaction)
       readings ← store.GetSeries(series) ; sort by (Ts, Seq)
       result ← RuleEngine.EvaluateSeries(series, readings, rules)
       alerts ← AlertCooldownPolicy.BuildAlerts(result.Episodes)
       store: SetStatuses, ReplaceEvaluations(series), ReplaceAlerts(series)   ← جایگزینی کامل مشتقات
       log episodes (Information) و alerts (Information)
7. save ProcessingRun(report) ; print report
```

**چرا idempotent است:** داده‌ی مشتق (statusها، evaluations و alerts) یک **تابع خالص** از (خوانش‌های ذخیره‌شده‌ی سری، rule set) است و برای هر سری به‌طور کامل جایگزین می‌شود. وقتی اجرای دوم هیچ خوانش جدیدی نیاورد و قوانین هم تغییری نکرده باشند، هیچ سری «affected» نیست و هیچ نوشتنی رخ نمی‌دهد. اگر خوانش دیررس بیاید، سری بازمحاسبه می‌شود و alert با همان `AlertId` تولید می‌شود، مگر اینکه `startTs` واقعاً جابه‌جا شود. کلیدهای طبیعی و PKها لایه‌ی دوم دفاع هستند.

**Trade-off (برای README):** هزینه‌ی بازمحاسبه‌ی هر سری O(n log n) است که برای حدود ۲۰۰ نقطه ناچیز است. برای سری‌های خیلی بزرگ، بازمحاسبه فقط از «آخرین نقطه‌ی پایدار پیش از کوچک‌ترین ts جدید» بهینه‌سازی بعدی است.

**SustainedEpisodeDetector (scan خطی):**

```
open = null
foreach r in ordered:
    if r.Value > threshold:
        open ??= new(start: r.Ts, peak: r.Value)
        open.LastAboveTs = r.Ts ; open.UpdatePeak(r) ; open.Members.Add(r)
    else if open != null:
        close(open, endTs: r.Ts, isOpen: false) ; open = null
if open != null: close(open, endTs: open.LastAboveTs /* = آخرین داده‌ی مشاهده‌شده‌ی سری */, isOpen: true)
qualifies = (LastAboveTs − StartTs) ≥ durationSeconds
```

> دقت: در حالت «باز»، `endTs` برابر ts **آخرین خوانش سری** است (PDF: «end of the observed data»). در این حالت آخرین خوانش سری همان `LastAboveTs` است.

**AlertCooldownPolicy:**

```
foreach ep in qualifyingEpisodes.OrderBy(StartTs):
    if current != null && ep.StartTs − current.EndTs ≤ cooldown → current.Merge(ep)   // EndTs, IsOpen, Peak, EpisodeCount++
    else → emit(current) ; current = Alert.From(ep)   // Id = hash(ruleId, series, ep.StartTs)
emit(current)
```

---

## ۵. فازها، تسک‌ها و Definition of Done

> ستون **Commit** پیام‌های پیشنهادی Conventional Commits است. هر commit کامپایل می‌شود و تست‌هایش سبز است، پس تاریخچه‌ی تدریجی و معنادار است (PDF §12).

### P0 — Bootstrap ‏(≈ 1h)

| تسک | Commit |
|---|---|
| `git init`، `.gitignore` (dotnet)، `global.json`، `Directory.Build.props`، `.editorconfig` | `chore: initialize repository and build settings` |
| ساخت sln و ۴ پروژه‌ی src و ۳ پروژه‌ی test با referenceها | `chore: scaffold clean-architecture solution` |
| کپی `readings.json` به `data/readings.jsonl`، `rules.json` نمونه، `docs/` | `chore: add seed data and design docs` |

**DoD:** `dotnet build` و `dotnet test` با صفر تست سبز هستند و تست معماری (Domain بدون reference) سبز است.

### P1 — Ingestion، Validation و Dedup ‏(≈ 3h) · Day 1 صبح

| تسک | تست‌ها |
|---|---|
| `ReadingKey`، `SensorReading`، `RawLine`، `Rejection` | — |
| `ReadingParser` با `Utf8JsonReader`/`JsonDocument`. بررسی نوع دقیق: رشته‌ی `"NaN"` → `InvalidValueType`؛ `ts` باید با `Z` یا `+00:00` تمام شود و با `DateTimeOffset.TryParseExact` و `CultureInfo.InvariantCulture` پارس شود | `ReadingParserTests`: یک case برای هر ۹ نمونه‌ی واقعی فایل + رکورد سالم + خط خالی |
| `ReadingValidator` و `MetricLimits` (options) | `ReadingValidatorTests`: `1e6`، `-9999` و `-3.2` → OutOfPhysicalRange؛ vibration منفی کوچک → valid |
| `Deduplicator` (first-wins و conflict) | `DeduplicatorTests`: identical، conflicting (اولی می‌ماند)، `ts` یکسان با `seq` متفاوت که dup نیست، ts با offset معادل |
| `IReadingSource` و `JsonlFileReadingSource` | تست روی فایل موقت |

**Commits:**
- `feat(domain): reading model and line parser with rejection reasons`
- `feat(domain): physical-range validation via metric limits`
- `feat(domain): first-wins deduplication with conflict detection`
- `feat(infra): streaming JSONL reading source`

**DoD:** روی فایل واقعی، تست parse-only عددهای **2150 / 1 malformed / 8 invalid / 38 dup** را نشان می‌دهد. پس از اعمال MetricLimits، invalidها حدود 11 تا می‌شوند. عدد دقیق در تست قفل می‌شود.

### P2 — Rule model و عملگرهای stateless ‏(≈ 2.5h) · Day 1 ظهر

| تسک | تست‌ها |
|---|---|
| `Rule`، `RuleParameters`، `RuleId`، `AppliesTo` | `RuleApplicabilityTests`: deviceId null، deviceId مشخص، متریک متفاوت، disabled |
| `IRuleOperator`، `IReadingOperator`، `ISeriesOperator`، `OperatorRegistry` | `OperatorRegistryTests`: نام ناشناخته؛ نام تکراری → exception در startup |
| `ComparisonOperator` (×5) و `BetweenOperator` و `ValidateDefinition` | `ComparisonOperatorTests` با `[Theory]` و مرزهای `=` و `±ε`؛ `BetweenOperatorTests` شامل دو سر و `min > max` نامعتبر |
| `RuleSetLoader` و `JsonFileRuleSource`، شامل id قطعی برای قانون بدون id | `RuleSetLoaderTests`: operator ناشناخته، پارامتر جاافتاده، id تکراری، disabled |

**Commits:**
- `feat(domain): rule model and applicability`
- `feat(domain): operator abstraction and registry`
- `feat(domain): comparison and between operators`
- `feat(app): rule set loading and validation from rules.json`

**DoD:** دروازه‌ی Q3 تصمیم‌گیری شده یا پیش‌فرضش ثبت شده است.

### P3 — SustainedAbove، RuleEngine و Classification ‏(≈ 3h) · Day 1 عصر — **مسیر بحرانی**

| تسک | تست‌ها |
|---|---|
| `SustainedEpisodeDetector` | `SustainedEpisodeDetectorTests`: مدت دقیقاً 30 ثانیه (qualifies)؛ 20 ثانیه (no)؛ مقدار = threshold که بالا نیست؛ episode باز؛ gap بیست‌ثانیه‌ای که episode را قطع نمی‌کند؛ ts یکسان با seq متفاوت؛ چند episode در یک سری |
| `SustainedAboveOperator`: violation برای اعضای qualifying episode با reason خوانا | `SustainedAboveOperatorTests`: **ورودی shuffle‌شده (۱۰ seed) → خروجی برابر با ورودی مرتب** |
| `RuleEngine.EvaluateSeries`: sort با `(Ts, Seq)`، stateless برای هر reading، stateful برای هر series و تجمیع violations | `RuleEngineTests`: چند قانون روی یک reading، هیچ قانون → acceptable، شمارش evaluations |
| `ReadingClassifier` | `ClassificationTests`: invalid و dup هرگز به engine نمی‌رسند (در تست P6 هم بررسی می‌شود) |
| **نمایش Extensibility**: افزودن `SustainedBelowOperator` *فقط در پروژه‌ی تست* و ثبت در registry | `ExtensibilityTests`: engine بدون تغییر از آن استفاده می‌کند |

**Commits:**
- `feat(domain): event-time sustained episode detection`
- `feat(domain): SustainedAbove operator`
- `feat(domain): rule engine per-series evaluation and classification`
- `test(domain): demonstrate adding an operator without modifying the engine`

**DoD:** هیچ ترتیب ورودی خروجی را تغییر نمی‌دهد.

### P4 — Alerting و Cooldown ‏(≈ 1.5h) · Day 2 صبح

| تسک | تست‌ها |
|---|---|
| `Alert`، `AlertId.From` (SHA-256 روی رشته‌ی canonical با ts به‌شکل ISO `O`) | `AlertIdTests`: پایداری و حساسیت به هر فیلد |
| `AlertCooldownPolicy` و cooldown در options (پیش‌فرض 300 ثانیه) | `AlertCooldownPolicyTests`: فاصله‌ی 60 ثانیه → merge (EpisodeCount=2، EndTs و Peak به‌روز)؛ 301 ثانیه → دو alert؛ **دقیقاً 300 ثانیه → merge** (مرز ≤)؛ سری یا قانون متفاوت → مستقل؛ episode غیرواجد → بی‌alert |

**Commit:** `feat(domain): episode-based alerts with cooldown deduplication`

### P5 — Persistence و Idempotency ‏(≈ 3h) · Day 2 صبح

| تسک | تست‌ها |
|---|---|
| `SensorRulesDbContext`، configurations، converterها (ticks)، indexها و Migration اولیه | — |
| Storeها (`ReplaceForSeries` به‌صورت delete و insert در transaction) | `EfReadingStoreTests` روی SQLite `:memory:` با connection باز |
| `ProcessReadingsHandler` (الگوریتم §۴) با `IUnitOfWork` | `ProcessReadingsHandlerTests` با source درون‌حافظه |
| `ProcessingRun` و `rulesetHash` | — |
| **تست idempotency (الزام صریح PDF):** فایل واقعی دو بار پردازش می‌شود. شمار سطرهای `Readings`، `RuleEvaluations` و `Alerts` و محتوای Alerts برابر می‌ماند و گزارش دوم `stored=0`، `alertsNew=0` نشان می‌دهد | `IdempotencyTests` |
| تست خوانش دیررس: اجرای دوم فقط با یک خوانش قدیمی‌تر که episode را طولانی می‌کند → alert با همان Id **به‌روز** می‌شود و تعداد alertها ثابت می‌ماند | `LateArrivalTests` |
| تست تغییر rules: غیرفعال کردن یک قانون و اجرای دوباره → evaluationها و alertهای آن قانون حذف می‌شوند | `RulesetChangeTests` |

**Commits:**
- `feat(infra): SQLite persistence with natural-key constraints`
- `feat(app): process readings use case with per-series recompute`
- `test(app): idempotent re-run and late-arrival scenarios`

### P6 — Processing Report و Logging ‏(≈ 1h) · Day 2 ظهر

| تسک | تست‌ها |
|---|---|
| `ProcessingReport`: همه‌ی شمارنده‌های PDF §9 + تفکیک دلیل rejection + conflicting dups + rules enabled/disabled/rejected + episodes + alerts جدید/ادغام‌شده | `ProcessingReportTests`: invariants ‏(`parsed + malformed (+blank) = total`، `parsed = stored + dup + invalid`، `acceptable + unacceptable = evaluated readings`) |
| `ProcessingReportFormatter` (جدول console) و `ILogger` structured با سطوح §5.11 PRD | `EndToEndReportTests`: اعداد قفل‌شده روی `data/readings.jsonl` |

**Commit:** `feat(app): processing report and structured event logging`

### P7 — Host، CLI و Aggregation API ‏(≈ 2h) · Day 2 ظهر

| تسک | تست‌ها |
|---|---|
| `Program.cs`: DI، options (`Input`، `Rules`، `Database`، `Alerting`، `Validation`)، `MigrateAsync` | — |
| CLI: ‏`process [--input] [--rules]` → پردازش، چاپ گزارش و خروج (exit code 0 یا 1)؛ بدون آرگومان → API، با `Processing:RunOnStartup` | — |
| `BucketAggregator` (domain) | `BucketAggregatorTests`: مرز `[from, to)`، bucket ناقص آخر، bucket خالی (`count: 0`، `null`) |
| `GET /api/v1/aggregates`: اعتبارسنجی → `400 ProblemDetails`، سقف 10,000 bucket | `AggregatesEndpointTests` (WebApplicationFactory + SQLite موقت): **unacceptable شمرده نمی‌شود**، پارامتر غلط → 400، سری ناموجود → 200 با bucketهای خالی |
| *(Should)* `GET /api/v1/alerts?deviceId=&metric=&ruleId=` | تست ساده |
| *(Could)* `GET /api/v1/readings?status=acceptable\|unacceptable` با violations، و `GET /health` | — |

**Commits:**
- `feat(api): host composition and process command`
- `feat(domain): bucket aggregation over acceptable readings`
- `feat(api): aggregates endpoint with input validation`
- `feat(api): alerts query endpoint`

### P8 — سخت‌سازی تست‌ها ‏(≈ 1h) · Day 2 عصر

- بازبینی پوشش با `coverlet.collector` و `dotnet test --collect:"XPlat Code Coverage"`. هدف: Domain حدود ۹۰٪ یا بیشتر.
- تست property-based سبک: ۵۰ shuffle تصادفی از فایل واقعی → خروجی یکسان، به‌جز dupهای متعارض که عمداً به ترتیب فایل وابسته‌اند. dupهای متعارض پیش از shuffle حذف می‌شوند.
- رفع warningها و نام‌گذاری.

**Commit:** `test: order-independence property test and coverage gaps`

### P9 — README و تحویل ‏(≈ 1.5h) · Day 2 عصر

**ساختار README (پوشش کامل PDF §5-11):**

1. Overview و Quick start: ‏`dotnet run … process`، `dotnet run` (API)، `dotnet test`، نمونه‌ی `curl`
2. Architecture: لایه‌ها، قانون وابستگی و چرایی Clean Architecture
3. Data handling: validation (جدول کدها)، duplicate policy (first-wins و دلیل)، invalid در برابر violation
4. Rule model و evaluation policy: semantics (Q3)، applicability، no-rule → acceptable، **How to add an operator** (گام‌به‌گام)
5. SustainedAbove: batch در برابر streaming (trade-off)، ordering، event time، start/end، gap، late arrivals
6. Alerting و cooldown: الگوریتم merge، مرز ≤، اندازه‌گیری از `endTs`
7. Idempotency: کلیدها، بازمحاسبه برای هر سری، ruleset hash
8. Aggregation: هم‌ترازی bucket، `[from, to)`، bucketهای خالی، مثال
9. Storage: چرا SQLite و نکته‌ی ticks
10. Processing report نمونه (خروجی واقعی)
11. Trade-offs، محدودیت‌ها و کارهای آینده
12. **AI tool usage disclosure**

**Commits:**
- `docs: README with design decisions and trade-offs`
- `chore: final cleanup`

*(Could)* `Dockerfile` و `docker compose`.

---

## ۶. زمان‌بندی

| روز | ساعت | فاز | نقطه‌ی بازبینی (checkpoint) |
|---|---|---|---|
| ۱ | 09–10 | P0 | build و test سبز |
| ۱ | 10–13 | P1 | ✔ اعداد پروفایل در تست |
| ۱ | 14–16:30 | P2 | ✔ دروازه‌ی Q3 |
| ۱ | 16:30–19:30 | P3 | ✔ تست shuffle سبز ← **اگر عقب افتادیم، Could‌ها حذف** |
| ۲ | 09–10:30 | P4 | — |
| ۲ | 10:30–13:30 | P5 | ✔ تست idempotency سبز |
| ۲ | 14–15 | P6 | ✔ گزارش واقعی چاپ شد |
| ۲ | 15–17 | P7 | ✔ endpoint با curl |
| ۲ | 17–18 | P8 | — |
| ۲ | 18–19:30 | P9 | ✔ push و تحویل |

**بافر:** حدود ۱ ساعت درون P8. موارد Could اولین قربانی‌ها هستند.

### MoSCoW

| Must | Should | Could | Won't |
|---|---|---|---|
| همه‌ی P0 تا P7 به‌جز موارد پایین، P9 | `GET /alerts`، تست late-arrival و ruleset-change، property test | `GET /readings`، `/health`، Docker، coverage report | صف و broker، auth، UI، CRUD قوانین، streaming با watermark |

---

## ۷. `rules.json` نمونه (موقت تا رسیدن فایل واقعی)

> **منسوخ:** نسخه‌ی نهایی در `data/rules.json` است و با این نمونه فرق دارد: ۱۱ قانون (قانون `R-PRESS-COMP01-SUST` اضافه شده)
> و `durationSeconds` قانون `R-VIB-FAN03-SUST` برابر ۲۰ است. اعداد گزارش در README بر اساس فایل نهایی‌اند.

قوانین طوری انتخاب شده‌اند که روی داده‌ی واقعی **همه‌ی مسیرها** فعال شوند: هر operator، قانون بدون deviceId، قانون disabled، episodeهای چندگانه برای cooldown و قانون نمونه‌ی PDF که با این داده عمداً alert نمی‌سازد. همه با **semantics شرط تخلف** (پیش‌فرض Q3) نوشته شده‌اند.

```json
[
  { "id": "R-OVERHEAT-PUMP01", "name": "Overheating Sustained", "enabled": true,
    "metric": "temperature", "deviceId": "PUMP-01", "operator": "SustainedAbove",
    "threshold": 80, "durationSeconds": 30 },
  { "id": "R-VIB-FAN03-SUST", "name": "Fan vibration sustained", "enabled": true,
    "metric": "vibration", "deviceId": "FAN-03", "operator": "SustainedAbove",
    "threshold": 4.5, "durationSeconds": 30 },
  { "id": "R-PRESS-PUMP02-SUST", "name": "Pump-02 overpressure sustained", "enabled": true,
    "metric": "pressure", "deviceId": "PUMP-02", "operator": "SustainedAbove",
    "threshold": 9.5, "durationSeconds": 60 },
  { "id": "R-TEMP-HIGH", "name": "Temperature high (all devices)", "enabled": true,
    "metric": "temperature", "operator": "GreaterThan", "threshold": 74 },
  { "id": "R-PRESS-LOW", "name": "Pressure low", "enabled": true,
    "metric": "pressure", "operator": "LessThan", "threshold": 3.0 },
  { "id": "R-VIB-CRIT", "name": "Vibration critical", "enabled": true,
    "metric": "vibration", "operator": "GreaterThanOrEqual", "threshold": 6.0 },
  { "id": "R-TEMP-COLD", "name": "Temperature too cold", "enabled": true,
    "metric": "temperature", "operator": "LessThanOrEqual", "threshold": 66.8 },
  { "id": "R-PRESS-DEADBAND", "name": "Pressure in unstable band", "enabled": true,
    "metric": "pressure", "deviceId": "PUMP-01", "operator": "Between", "min": 9.2, "max": 9.4 },
  { "id": "R-VIB-ZERO", "name": "Vibration stuck at zero", "enabled": true,
    "metric": "vibration", "operator": "Equal", "threshold": 0.0, "tolerance": 1e-9 },
  { "id": "R-COMP-PRESS-DISABLED", "name": "Compressor pressure (disabled)", "enabled": false,
    "metric": "pressure", "deviceId": "COMP-01", "operator": "GreaterThan", "threshold": 5.0 }
]
```

> آستانه‌ها پس از P3 با اجرای واقعی تنظیم نهایی می‌شوند تا هر قانون دست‌کم یک تخلف داشته باشد. استثناها عمدی‌اند: `R-OVERHEAT-PUMP01`، `R-VIB-ZERO` و قانون disabled.

**`appsettings.json` → `Validation:MetricLimits` (پیش‌فرض):**

| metric | min | max |
|---|---|---|
| temperature | -50 | 200 |
| pressure | 0 | 100 |
| vibration | -50 | 50 |

---

## ۸. ریسک‌های اجرایی و پاسخ

| ریسک | نشانه | پاسخ |
|---|---|---|
| مقایسه‌ی `DateTimeOffset` در SQLite | ترتیب یا فیلتر غلط در aggregation | ذخیره به‌صورت ticks (از P5) و تست مرزی |
| `rules.json` واقعی Q3 را برعکس کند | پس از P2 برسد | فقط `IsViolated` در operatorها و جدول تست‌ها عوض می‌شود. حدود ۳۰ دقیقه |
| P3 طول بکشد | تا 19:30 روز ۱ تست shuffle سبز نشده | Could‌ها حذف و property test به حداقل برسد |
| عدم انطباق invariants گزارش | تست E2E شکست بخورد | شمارنده‌ها فقط در handler افزایش یابند و یک منبع حقیقت داشته باشند |
| فایل با پسوند `.json` تحویل شده | — | rename به `.jsonl` در repo و ذکر در README |

---

## ۹. معیار «آماده‌ی تحویل»

- [ ] `dotnet test` سبز است و تست‌های الزامی PDF §5-10 هر کدام دست‌کم یک تست نام‌دار دارند: dedup، SustainedAbove out-of-order، cooldown، idempotent re-run و aggregation.
- [ ] `dotnet run -- process` روی `data/readings.jsonl` گزارش کامل §9 را با اعداد واقعی چاپ می‌کند و اجرای دوم «۰ جدید» نشان می‌دهد.
- [ ] `curl` روی `/api/v1/aggregates` نتیجه‌ی درست برمی‌گرداند.
- [ ] README همه‌ی ۱۲ بخش را دارد، از جمله افشای ابزار AI.
- [ ] حدود ۲۰ commit تدریجی دارد و هیچ commit کد شکسته ندارد.
- [ ] repo push شده است (آدرس remote را کاربر تعیین می‌کند).
