# PRD — سرویس دریافت داده‌ی سنسور، موتور قوانین حالت‌مند و هشدار

| | |
|---|---|
| **وضعیت** | پیش‌نویس v0.1 |
| **منبع** | Technical Task — Backend Engineer (danatadbir / i4Twins) |
| **زمان‌بندی** | ۲ روز کاری |
| **پشته‌ی پیشنهادی** | C# / .NET 8 (LTS)، ASP.NET Core Minimal API، SQLite + EF Core، xUnit |
| **داده‌ی ورودی** | `readings.jsonl` (۲۱۵۰ خط) + `rules.json` (⚠️ هنوز در دست نیست) |

---

## ۱. خلاصه

یک سرویس بک‌اند کوچک که:

1. خوانش‌های عددی سنسور را از فایل JSONL می‌خواند.
2. رکوردهای تکراری و نامعتبر را پاک‌سازی و شمارش می‌کند.
3. هر خوانش معتبر را با قوانین تعریف‌شده در `rules.json` ارزیابی می‌کند. این قوانین شامل یک عملگر حالت‌مند و مبتنی بر زمان به نام `SustainedAbove` هستند.
4. هر خوانش را **قابل‌قبول** یا **غیرقابل‌قبول** طبقه‌بندی می‌کند.
5. برای تخلف‌های پایدار **هشدار** می‌سازد و هشدارها را با cooldown از تکرار محافظت می‌کند.
6. تجمیع زمانی (bucketed aggregation) داده‌های قابل‌قبول را از طریق یک GET API ارائه می‌دهد.
7. **Idempotent** است: اجرای دوباره روی همان فایل هیچ داده یا هشدار تکراری نمی‌سازد.

## ۲. اهداف و غیر‌اهداف

### اهداف (به ترتیب وزن در ارزیابی)

| # | هدف | معیار ارزیابی متناظر |
|---|---|---|
| G1 | مقاومت در برابر داده‌ی کثیف: تکراری، نامعتبر و نامرتب | §11-(1) |
| G2 | درستی موتور قوانین: همه‌ی عملگرها، applicability و دلیل تخلف | §11-(2) |
| G3 | درستی هشدار: تشخیص episode، زمان شروع/پایان و cooldown | §11-(3) |
| G4 | Idempotency در پردازش مجدد | §11-(4) |
| G5 | تجمیع درست و فقط روی خوانش‌های قابل‌قبول | §11-(5) |
| G6 | معماری تمیز با domain مستقل از زیرساخت و قابل توسعه | §11-(6)(8) |
| G7 | تست‌های معنادار، README شفاف و تاریخچه‌ی commit تدریجی | §11-(7)(9) |

### خارج از محدوده

صف پیام، broker، Kubernetes، احراز هویت، رابط کاربری، استقرار production و CRUD برای قوانین (قوانین فقط seed data هستند).

---

## ۳. یافته‌های پروفایل داده‌ی واقعی

فایل `readings.json` تحویلی بررسی شد. فرمت آن JSONL است، با اینکه پسوندش `.json` است. این یافته‌ها مبنای تصمیم‌ها و تست‌های این سند هستند:

| مورد | مقدار | پیامد طراحی |
|---|---|---|
| کل خطوط | **2150** | — |
| خط malformed | **1** (خط 1201، JSON ناقص و بریده‌شده) | parse خط‌به‌خط و ادامه بدون crash |
| رکورد معنایی‌نامعتبر | **8** | قوانین اعتبارسنجی بخش §5.2 |
| ↳ `value: null` · `metric: null` · نبود `deviceId` · `deviceId: ""` · `seq: null` · `value: "NaN"` (رشته) · `ts: 2025-06-31…` (تاریخ ناموجود) · `ts` بدون `Z` (غیر UTC) | | |
| رکورد ساختاراً سالم | **2141** | — |
| گروه‌های تکراری (کلید چهارتایی یکسان) | **38** گروه، یعنی **38** نسخه‌ی اضافه | سیاست dedup |
| ↳ تکراری با value یکسان | 30 | بی‌خطر |
| ↳ تکراری با **value متفاوت** | **8** | سیاست first-wins باید آگاهانه باشد و تعارض‌ها log شوند |
| `(deviceId, metric, ts)` یکسان با `seq` متفاوت | **4** | طبق تعریف تکراری نیستند. ترتیب درون سری با `(ts, seq)` تعیین می‌شود |
| مقادیر sentinel/غیرفیزیکی | `temperature = 1000000`، `vibration = -9999`، `pressure = -3.2` | اعتبارسنجی بازه‌ی فیزیکی (§5.2، سؤال باز Q2) |
| مقادیر منفی vibration | **92** مورد که بخشی از نویز عادی PUMP-01 است | منفی بودن vibration به‌خودی‌خود نامعتبر نیست |
| دستگاه‌ها × متریک‌ها | 4 دستگاه (`PUMP-01`، `PUMP-02`، `COMP-01`، `FAN-03`)، **10 سری** | state برای هر سری `(deviceId, metric)` |
| بازه‌ی زمانی | `2025-06-01T08:00:00Z` تا `08:34:50Z` (حدود ۳۵ دقیقه) | پیش‌فرض‌های مثال API |
| فاصله‌ی نمونه‌برداری | **10 ثانیه** (یک gap بیست‌ثانیه‌ای) | معنای «duration» در SustainedAbove |
| نامرتب بودن | **2091 از 2141** رکورد نسبت به ماکزیمم قبلی سری خود عقب‌ترند (عملاً shuffle کامل) | پردازش streaming با watermark عملاً بی‌فایده است → **batch: sort then scan** |
| `seq` نسبت به `ts` | در 4 مورد یکنواخت نیست | ترتیب با event time است، نه با `seq` |
| بازه‌های بالای آستانه | episodeهای طولانی در `FAN-03/vibration` (چند episode با فاصله‌ی کوتاه)، `PUMP-02/pressure`، `PUMP-01/pressure`، `FAN-03/temperature` | سناریوهای طبیعی برای تست cooldown merge |

> ⚠️ **نکته**: دمای `PUMP-01` در کل فایل بیشینه‌ی حدود 70.1 دارد. پس قانون نمونه‌ی سند (`PUMP-01`, `temperature`, `> 80`) با این داده **هرگز** فعال نمی‌شود. تنها دمای بالای 80 همان sentinel `1000000` است که در اعتبارسنجی رد می‌شود. برای قضاوت درباره‌ی هشدارها باید `rules.json` واقعی را دید (Q1).

---

## ۴. کاربران و سناریوها

| پرسونا | نیاز |
|---|---|
| **ارزیاب فنی / reviewer** | اجرای سریع با یک دستور، دیدن گزارش پردازش با اعداد واقعی، اجرای تست‌ها و فهم تصمیم‌ها از README |
| **اپراتور یا مهندس پایش** (کاربر فرضی دامنه) | دیدن هشدار episodeهای پایدار بدون اسپم و دریافت آمار سالم یک سری زمانی برای نمودار |
| **توسعه‌دهنده‌ی بعدی** | افزودن عملگر، منبع ورودی یا نوع تجمیع جدید بدون دست زدن به کد ارزیابی موجود |

**User Stories اصلی**

- **US-1**: به‌عنوان اپراتور، می‌خواهم فایل خوانش‌ها پردازش شود و داده‌ی خراب سرویس را از کار نیندازد.
- **US-2**: به‌عنوان اپراتور، می‌خواهم برای هر خوانش بدانم قابل‌قبول است یا نه و اگر نیست، کدام قانون و به چه دلیل نقض شده.
- **US-3**: به‌عنوان اپراتور، می‌خواهم برای هر دوره‌ی داغ‌شدن پایدار فقط **یک** هشدار با زمان شروع و پایان بگیرم.
- **US-4**: به‌عنوان اپراتور، می‌خواهم میانگین، کمینه، بیشینه و تعداد هر بازه‌ی زمانی را فقط روی داده‌ی سالم ببینم.
- **US-5**: به‌عنوان مسئول عملیات، می‌خواهم اجرای دوباره‌ی همان فایل بی‌خطر باشد.
- **US-6**: به‌عنوان مسئول قوانین، می‌خواهم یک قانون را فقط با ویرایش `rules.json` اضافه یا غیرفعال کنم.

---

## ۵. نیازمندی‌های عملکردی

### ۵.1 دریافت داده (Ingestion)

| ID | نیازمندی | معیار پذیرش |
|---|---|---|
| FR-ING-1 | خواندن فایل خط‌به‌خط به‌صورت streaming و بدون بارگذاری کل فایل در حافظه | فایل 2150 خطی بدون خطا پردازش شود و حافظه مستقل از حجم فایل باشد (جز state سری‌ها) |
| FR-ING-2 | منبع ورودی پشت abstraction قرار گیرد (`IReadingSource`) | افزودن منبع جدید فقط با یک کلاس جدید ممکن باشد |
| FR-ING-3 | شماره‌ی خط هر رکورد برای log و گزارش نگه داشته شود | log ردکردن‌ها شماره‌ی خط و دلیل را نشان دهد |
| FR-ING-4 | مسیر فایل‌ها از config یا آرگومان CLI قابل تنظیم باشد | `--input`، `--rules` |
| FR-ING-5 | خط خالی شمرده شود ولی به‌عنوان invalid ثبت نشود (یا جداگانه گزارش شود) | سیاست در README مستند شود |

### ۵.2 اعتبارسنجی (Validation)

یک رکورد **نامعتبر** است اگر هر یک از شرایط زیر برقرار باشد. هر رکورد نامعتبر با **کد دلیل** شمارش و log می‌شود:

| کد | شرط |
|---|---|
| `MALFORMED_JSON` | خط JSON معتبر نیست یا object نیست |
| `MISSING_FIELD` | یکی از `deviceId`، `metric`، `ts`، `value` یا `seq` وجود ندارد یا `null` است |
| `EMPTY_DEVICE_ID` / `EMPTY_METRIC` | رشته‌ی خالی یا فقط فاصله |
| `INVALID_VALUE_TYPE` | `value` عدد JSON نیست. رشته‌ی `"NaN"` هم پذیرفته نمی‌شود |
| `NON_FINITE_VALUE` | `NaN` یا `±Infinity` |
| `INVALID_SEQ` | `seq` عدد صحیح نیست یا منفی است |
| `INVALID_TIMESTAMP` | ISO-8601 نیست یا تاریخ ناموجود است (`06-31`) |
| `NON_UTC_TIMESTAMP` | پسوند `Z` یا offset صفر ندارد. ⟵ تصمیم: **رد می‌شود** و حدس زده نمی‌شود |
| `UNKNOWN_METRIC` | (اختیاری) متریک خارج از لیست مجاز config |
| `OUT_OF_PHYSICAL_RANGE` | مقدار خارج از بازه‌ی فیزیکی متریک، طبق config (Q2) |

- **FR-VAL-1**: اعتبارسنجی در لایه‌ی Domain/Application انجام شود و نتیجه‌اش یک `Result` باشد، نه exception.
- **FR-VAL-2**: بازه‌های فیزیکی **داده** هستند (`appsettings.json` → `MetricLimits`)، نه کد.
- **FR-VAL-3**: مرز مفهومی رعایت شود: **داده‌ی غیرممکن = invalid** (مثل sentinel ‎`-9999`‎) و **داده‌ی ممکن ولی خارج از مشخصات = rule violation**.

### ۵.3 حذف تکراری‌ها (Deduplication)

- **FR-DUP-1**: کلید تکراری `(deviceId, metric, ts, seq)` است و `ts` پس از نرمال‌سازی به UTC instant مقایسه می‌شود.
- **FR-DUP-2**: **سیاست: First-wins به ترتیب فایل.** دلایل:
  - با idempotency سازگار است: در اجرای مجدد، رکورد ذخیره‌شده‌ی قبلی برنده می‌ماند و `INSERT … ON CONFLICT DO NOTHING` همین سیاست را در DB هم اعمال می‌کند.
  - قطعی (deterministic) و قابل توضیح است.
  - last-wins باعث می‌شود یک اجرای دوباره طبقه‌بندی و هشدارهای قبلی را بی‌صدا تغییر دهد.
- **FR-DUP-3**: تکراری‌هایی که value متفاوت دارند (۸ مورد) با سطح **Warning** و هر دو مقدار log شوند و در گزارش شمارنده‌ی جداگانه‌ی `conflicting duplicates` داشته باشند.
- **FR-DUP-4**: رکوردهایی که `(deviceId, metric, ts)` یکسان ولی `seq` متفاوت دارند تکراری **نیستند** و هر دو ذخیره می‌شوند.
- **FR-DUP-5**: dedup هم داخل یک اجرا (HashSet) و هم بین اجراها (unique index در DB) اعمال شود.

### ۵.4 مدل قوانین (Rules as Seed Data)

```jsonc
{
  "id": "R-OVERHEAT-PUMP01",          // پایدار و یکتا؛ کلید idempotency به آن وابسته است
  "name": "Overheating Sustained",
  "enabled": true,
  "metric": "temperature",
  "deviceId": "PUMP-01",              // اختیاری؛ null یعنی همه‌ی دستگاه‌ها
  "operator": "SustainedAbove",
  "threshold": 80,                    // GreaterThan/…/Equal/SustainedAbove
  "min": null, "max": null,           // Between
  "durationSeconds": 30,              // SustainedAbove
  "tolerance": null                   // Equal (اختیاری، پیش‌فرض 1e-9)
}
```

| ID | نیازمندی |
|---|---|
| FR-RULE-1 | `rules.json` در startup بارگذاری و اعتبارسنجی شود: id یکتا، operator شناخته‌شده، پارامترهای لازم موجود و `min ≤ max`. |
| FR-RULE-2 | قانون نامعتبر با **Error log** رد شود و در گزارش با `rules rejected` شمرده شود. بقیه‌ی قوانین بارگذاری می‌شوند. (جایگزین: fail-fast؛ Q4) |
| FR-RULE-3 | اگر `id` در فایل نبود، یک id قطعی از hash محتوای قانون ساخته شود و در README توضیح داده شود. |
| FR-RULE-4 | افزودن یا فعال/غیرفعال کردن قانون فقط تغییر داده باشد. قانون disabled بارگذاری می‌شود ولی ارزیابی نمی‌شود. |
| FR-RULE-5 | **Applicability**: قانون روی خوانش اعمال می‌شود اگر `enabled` باشد، `rule.metric == reading.metric` و `rule.deviceId` یا null باشد یا برابر `reading.deviceId`. مقایسه case-sensitive است (Q5). |

### ۵.5 عملگرها

| Operator | پارامتر | نوع | شرط |
|---|---|---|---|
| `GreaterThan` | threshold | stateless | `v > t` |
| `GreaterThanOrEqual` | threshold | stateless | `v ≥ t` |
| `LessThan` | threshold | stateless | `v < t` |
| `LessThanOrEqual` | threshold | stateless | `v ≤ t` |
| `Equal` | threshold, tolerance? | stateless | `|v − t| ≤ tolerance` |
| `Between` | min, max | stateless | `min ≤ v ≤ max` (شامل دو سر) |
| `SustainedAbove` | threshold, durationSeconds | **stateful** | §5.6 |

> 🔴 **مهم‌ترین ابهام (Q3) — معنای شرط**: متن سند در دو جا دو برداشت متفاوت را القا می‌کند.
> «acceptable when it *satisfies* all applicable rules» یعنی قانون **شرط سلامت** است.
> «SustainedAbove is *violated* when … stays above» و نام «Overheating Sustained» یعنی قانون **شرط خرابی** است.
> **پیشنهاد:** هر قانون یک **شرط تخلف** است، یعنی `GreaterThan 75` به معنای «اگر v > 75 تخلف است». این برداشت با `SustainedAbove` یکدست است. تصمیم نهایی پس از دیدن `rules.json` گرفته و در README صریح نوشته شود. طراحی طوری است که این برداشت فقط در یک نقطه (`RuleEvaluator`) اعمال شود.

**توسعه‌پذیری (Open/Closed)**

- `IReadingOperator` برای عملگرهای stateless: `Evaluate(rule, reading) → RuleOutcome`.
- `ISeriesOperator` برای عملگرهای stateful: `Evaluate(rule, orderedSeries) → (perReadingOutcomes, episodes)`.
- `OperatorRegistry` عملگرها را بر اساس نام از DI می‌گیرد و در آن `switch` وجود ندارد.
- افزودن عملگر جدید (مثل `SustainedBelow` یا `RateOfChange`) یعنی یک کلاس جدید به‌علاوه‌ی یک ثبت در DI. کد ارزیابی موجود تغییر نمی‌کند. این مسیر با یک تست و یک بخش در README نشان داده می‌شود.

### ۵.6 عملگر حالت‌مند SustainedAbove

**راهبرد انتخاب‌شده: Batch (sort then scan) برای هر سری.**

| گزینه | مزایا | معایب | تصمیم |
|---|---|---|---|
| Streaming با watermark و allowed lateness | مناسب داده‌ی بی‌انتها و حافظه‌ی محدود | با داده‌ای که ۹۷٪ آن نامرتب است، تقریباً همه‌چیز «دیررس» می‌شود. پیچیدگی زیاد و نتیجه وابسته به ترتیب فایل است | ❌ |
| **Batch: گروه‌بندی بر اساس سری، sort با `(ts, seq)` و پیمایش خطی** | قطعی و مستقل از ترتیب فایل، ساده و قابل تست، O(n log n) | کل سری باید در حافظه یا DB باشد، که برای این مقیاس (حدود ۲۰۰ نقطه در هر سری) بی‌اهمیت است | ✅ |

**تعاریف دقیق (مبتنی بر event time):**

1. **State** برای هر `(ruleId, deviceId, metric)` نگه داشته می‌شود و شامل `episodeStart`، `peak`، `lastAboveTs` و `readingsInEpisode` است.
2. **شروع episode** اولین خوانشی است با `v > threshold` (اکید) که قبلش خوانش بالای آستانه نبوده.
3. **پایان episode** اولین خوانش بعدی با `v ≤ threshold` است و `endTs` برابر `ts` همان خوانش می‌شود. اگر داده پیش از افت تمام شود، `endTs` برابر `ts` آخرین خوانش مشاهده‌شده است و `isOpen = true`.
4. **مدت** برابر `lastAboveTs − episodeStart` است. episode وقتی **واجد شرایط** می‌شود که مدت ≥ `durationSeconds` باشد. با نمونه‌برداری ۱۰ ثانیه‌ای و duration برابر ۳۰، یعنی دست‌کم ۴ خوانش متوالی بالای آستانه.
5. **Gap**: نبودِ خوانش episode را قطع نمی‌کند و فقط خوانش `≤ threshold` آن را پایان می‌دهد. پارامتر اختیاری `maxGapSeconds` برای آینده پیش‌بینی می‌شود (Q6).
6. **دو خوانش با `ts` یکسان** (seq متفاوت) با `seq` مرتب می‌شوند.
7. **دیررسی بین اجراها**: اگر اجرای بعدی برای سری‌ای خوانش قدیمی‌تر بیاورد، آن سری از روی **همه‌ی خوانش‌های ذخیره‌شده** دوباره محاسبه می‌شود (recompute per affected series). کلیدهای قطعی در §5.9 تضمین می‌کنند این کار تکرار ایجاد نمی‌کند.

**اثر بر طبقه‌بندی (Q7):** پیشنهاد این است که همه‌ی خوانش‌های یک episode **واجد شرایط** (از `startTs` تا آخرین خوانش بالای آستانه) با این قانون **unacceptable** علامت بخورند و دلیلشان ذکر شود، مثلاً:
`"temperature > 80 for 50s (≥30s) since 08:12:10Z"`.
خوانش‌های episodeهای کوتاه‌تر از duration از نظر این قانون acceptable می‌مانند.

### ۵.7 طبقه‌بندی

- **FR-CLS-1**: یک خوانش **unacceptable** است اگر دست‌کم یک قانون فعال و قابل‌اعمال نقض شده باشد. در این صورت لیست `violations[]` شامل `ruleId`، `ruleName`، `operator`، پارامترها، مقدار واقعی و `reason` خوانا است.
- **FR-CLS-2**: اگر هیچ قانون فعالی اعمال نشود، خوانش **acceptable** است و در log سطح Debug ثبت می‌شود. این سیاست در README آمده است.
- **FR-CLS-3**: خوانش‌های invalid و duplicate هرگز به ارزیابی نمی‌رسند و در شمارنده‌ی unacceptable نیستند.
- **FR-CLS-4**: لیست‌های acceptable و unacceptable جدا نگه داشته می‌شوند: ستون `Status` و query یا view جدا. (اختیاری) `GET /readings?status=` برای مشاهده.

### ۵.8 هشدار (Alerting)

**رکورد Alert:**
`alertId`، `ruleId`، `deviceId`، `metric`، `startTs`، `endTs`، `isOpen`، `peakValue`، `peakTs`، `threshold`، `durationSeconds`، `episodeCount` (تعداد episodeهای ادغام‌شده) و `raisedAtEventTs = startTs + durationSeconds`.

**Cooldown، با پیش‌فرض ۵ دقیقه و قابل تنظیم (`Alerting:CooldownSeconds`)، بر اساس event time:**

```
برای هر (rule, deviceId, metric)، episodeهای واجد شرایط را به ترتیب startTs پیمایش کن:
  اگر alert فعلی وجود ندارد                        → alert جدید
  وگرنه اگر episode.startTs − alert.endTs ≤ cooldown  → ادغام: endTs و peak به‌روز می‌شوند، episodeCount++
  وگرنه                                              → alert جدید
```

- این الگوریتم «یک episode یک alert» را تضمین می‌کند و episodeهای نزدیک به هم (مثل `FAN-03/vibration` که چند بار با فاصله‌ی چند ثانیه زیر آستانه رفته) در یک alert ادغام می‌شوند.
- episodeهایی که بیش از cooldown از هم فاصله دارند alert جداگانه می‌گیرند.
- ادغام‌ها با سطح Information log می‌شوند (`suppressed by cooldown`).
- **تصمیم:** cooldown از **`endTs` هشدار قبلی** سنجیده می‌شود، نه از `startTs` آن. دلیلش این است که یک episode طولانی نباید پیش از تمام شدنش alert دوم بسازد. (Q8)

### ۵.9 Idempotency و راهبرد کلیدگذاری

| موجودیت | کلید طبیعی یا قطعی | مکانیزم |
|---|---|---|
| Reading | `(DeviceId, Metric, TsUtc, Seq)` | Unique index + insert-if-absent (first-wins) |
| RuleResult | `(ReadingKey, RuleId)` | Unique index + upsert |
| Alert | `AlertId = SHA-256(ruleId \| deviceId \| metric \| startTs)` | Unique index + upsert. پس از recompute، alert با همان کلید **به‌روز** می‌شود، مثلاً اگر `endTs` یا `isOpen` تغییر کرده باشد، و تکثیر نمی‌شود |
| ProcessingRun | `RunId` + hash فایل | فقط برای audit و گزارش. اجرای دوباره **مسدود نمی‌شود**، بلکه بی‌اثر است |

- **FR-IDEM-1**: دو بار اجرای پیاپی روی یک فایل تعداد سطرهای `Readings`، `RuleResults` و `Alerts` را تغییر نمی‌دهد.
- **FR-IDEM-2**: گزارش اجرای دوم به‌طور شفاف `new readings stored: 0` و `already present: N` را نشان می‌دهد.
- **FR-IDEM-3**: تست integration روی SQLite (فایل یا in-memory connection مشترک) این رفتار را اثبات می‌کند.
- **FR-IDEM-4**: نوشتن نتایج هر اجرا درون یک transaction انجام شود.

### ۵.10 API تجمیع

```
GET /api/v1/aggregates?deviceId=PUMP-01&metric=temperature
                      &from=2025-06-01T08:00:00Z&to=2025-06-01T08:35:00Z
                      &bucketSeconds=300
```

| ID | نیازمندی |
|---|---|
| FR-AGG-1 | bucketها با طول برابر از `from` هم‌تراز می‌شوند. بازه‌ها `[from + k·b, from + (k+1)·b)` هستند و کل بازه `[from, to)` است. bucket آخر به `to` بریده می‌شود و این در README ذکر می‌شود. |
| FR-AGG-2 | خروجی هر bucket شامل `bucketStart`، `count`، `avg`، `min` و `max` است و **فقط** از خوانش‌های acceptable محاسبه می‌شود. |
| FR-AGG-3 | **bucketهای خالی برگردانده می‌شوند** با `count: 0` و `avg/min/max: null`. دلیل: خروجی پیش‌بینی‌پذیر برای نمودار و تمایز صریح بین «داده نبود» و «صفر». |
| FR-AGG-4 | اعتبارسنجی ورودی: پارامترهای اجباری، `from < to`، `bucketSeconds > 0`، سقف تعداد bucket (مثلاً 10,000). خطا به‌صورت `400` با `ProblemDetails` برمی‌گردد. |
| FR-AGG-5 | سری ناموجود `200` با bucketهای خالی برمی‌گرداند، نه `404`. این تصمیم مستند می‌شود. |
| FR-AGG-6 | منطق تجمیع پشت `IAggregation` قرار دارد تا تجمیع‌های جدید (p95، sum، stddev) بدون تغییر endpoint اضافه شوند. محاسبه در query سمت DB انجام می‌شود یا در حافظه روی داده‌ی فیلترشده. |

**نمونه‌ی خروجی:**

```json
{
  "deviceId": "PUMP-01", "metric": "temperature",
  "from": "2025-06-01T08:00:00Z", "to": "2025-06-01T08:35:00Z", "bucketSeconds": 300,
  "buckets": [
    { "bucketStart": "2025-06-01T08:00:00Z", "count": 30, "avg": 68.91, "min": 67.8, "max": 70.11 },
    { "bucketStart": "2025-06-01T08:05:00Z", "count": 0,  "avg": null,  "min": null, "max": null }
  ]
}
```

### ۵.11 گزارش پردازش و Logging

در پایان هر اجرا یک گزارش جدولی در console چاپ و به‌صورت structured log هم ثبت می‌شود:

| شمارنده | تعریف دقیق |
|---|---|
| Total lines read | تعداد کل خطوط فایل |
| Parsed readings | خطوطی که JSON معتبر بودند و به object تبدیل شدند |
| Invalid records rejected | malformed و نامعتبر معنایی، با تفکیک کد دلیل |
| Duplicates removed | درون فایل و در برابر DB، به‌علاوه‌ی تعداد `conflicting` |
| Stored readings | خوانش‌های **جدید** ذخیره‌شده در این اجرا (و کل موجود در DB) |
| Rules loaded | به تفکیک enabled، disabled و rejected |
| Rule evaluations performed | تعداد جفت‌های (reading, applicable enabled rule) |
| Acceptable readings / Unacceptable readings | — |
| Rule violations | تعداد رکوردهای تخلف. یک خوانش می‌تواند چند تخلف داشته باشد |
| Sustained episodes detected | واجد شرایط و ناواجد شرایط |
| Alerts generated | جدید، به‌روزشده و ادغام‌شده با cooldown |

**تساوی‌هایی که در تست بررسی می‌شوند:**

- `parsed + malformed (+ blank) = total lines`
- `parsed = stored + duplicates + semantic invalid`
- `acceptable + unacceptable = تعداد خوانش‌های ارزیابی‌شده`

**سطوح log:**

| سطح | رویدادها |
|---|---|
| Warning | رکوردهای ردشده و تکراری‌های متعارض |
| Information | episode واجد شرایط، alert raised و ادغام با cooldown |
| Error | قانون نامعتبر |
| Debug | جزئیات ارزیابی |

---

## ۶. نیازمندی‌های غیرعملکردی

| ID | نیازمندی |
|---|---|
| NFR-1 | **معماری**: Clean Architecture با پروژه‌های `Domain`، `Application`، `Infrastructure` و `Api`. Domain هیچ وابستگی به EF، ASP.NET یا IO ندارد. |
| NFR-2 | منطق اعتبارسنجی، dedup، applicability، ارزیابی، state پایدار، alerting و طبقه‌بندی در Domain/Application است، **نه** در controller یا repository. |
| NFR-3 | **پیچیدگی**: پارس O(n)، dedup O(n) با HashSet، ارزیابی stateless O(n·r)، پایدار O(n log n) برای sort و تجمیع O(m + B). حافظه: O(n) فقط برای سری‌ها. |
| NFR-4 | **Determinism**: خروجی مستقل از ترتیب خطوط فایل است، به‌جز انتخاب first-wins در تکراری‌های متعارض که عمداً به ترتیب فایل وابسته است. یک تست property-based با shuffle این را نشان می‌دهد. |
| NFR-5 | **Robustness**: هیچ رکوردی سرویس را crash نمی‌کند. خطای IO و خطای DB پیام روشن و exit code غیرصفر دارند. |
| NFR-6 | **Testability**: زمان با `TimeProvider` تزریق می‌شود و processing time هرگز در منطق دامنه استفاده نمی‌شود. |
| NFR-7 | **Observability**: `ILogger` با structured logging. (اختیاری) Serilog console. |
| NFR-8 | **اجرا**: `dotnet run` با یک دستور، `dotnet test` سبز و (اختیاری) `Dockerfile`/`docker compose`. |
| NFR-9 | **Storage — SQLite + EF Core**: پایداری بین اجراها برای اثبات idempotency لازم است و in-memory آن را نشان نمی‌دهد. unique index کلیدها را در سطح DB تضمین می‌کند و کار بدون سرور است. Repositoryها پشت interface هستند. |

---

## ۷. طراحی سطح بالا

```
src/
  SensorRules.Domain/          Reading, ReadingKey, Rule, RuleOutcome, Violation,
                               SustainedEpisode, Alert, Validation, Operators (+Registry),
                               SustainedAboveEvaluator, AlertCooldownPolicy, Classifier
  SensorRules.Application/     ProcessReadingsUseCase (orchestration), ProcessingReport,
                               GetAggregatesQuery, Ports: IReadingSource, IRuleSource,
                               IReadingRepository, IAlertRepository, IUnitOfWork
  SensorRules.Infrastructure/  JsonlReadingSource, JsonRuleSource, EF Core DbContext (SQLite),
                               Repositories, Migrations
  SensorRules.Api/             Minimal API (GET /aggregates, GET /alerts, GET /readings),
                               CLI entry: `process --input … --rules …`, DI composition root
tests/
  SensorRules.Domain.Tests/    unit
  SensorRules.Application.Tests/ use-case + idempotency (SQLite)
  SensorRules.Api.Tests/       WebApplicationFactory برای aggregation
```

**جریان پردازش:**

```
Read lines → Parse → Validate → Dedup (in-run + DB) → Persist new readings
   → Group affected series → Sort (ts, seq)
   → Stateless operators per reading + Stateful operators per series
   → Classify → Build episodes → Cooldown → Upsert RuleResults/Alerts (tx)
   → Print report
```

**حالت اجرا:**

- `dotnet run --project src/SensorRules.Api -- process` فقط پردازش می‌کند و گزارش را چاپ می‌کند.
- `dotnet run --project src/SensorRules.Api` اگر `Processing:RunOnStartup=true` باشد ابتدا پردازش را انجام می‌دهد، سپس API را بالا می‌آورد.

---

## ۸. استراتژی تست (حداقل الزامی + پیشنهادی)

| حوزه | تست‌ها |
|---|---|
| Parsing/Validation | هر ۹ نوع خطای مشاهده‌شده در داده‌ی واقعی (malformed، null value و …) و پذیرش رکورد سالم |
| Dedup | تکراری یکسان، تکراری متعارض (first-wins و شمارنده‌ی conflict)، `ts` یکسان با `seq` متفاوت که تکراری نیست، dedup در برابر DB |
| Stateless operators | هر عملگر روی مرزها (`=`, `±ε`)، `Between` شامل دو سر، applicability (deviceId null یا مشخص، rule غیرفعال، metric متفاوت)، و حالت بدون قانون → acceptable |
| **SustainedAbove** | ورودی مرتب و همان ورودی shuffle‌شده با **خروجی یکسان**؛ دقیقاً برابر duration (مرز ≥)؛ کمتر از duration که alert ندارد؛ برابر threshold که بالا حساب نمی‌شود (اکید)؛ episode باز تا انتهای داده؛ gap؛ `ts` یکسان |
| **Cooldown** | دو episode با فاصله‌ی کمتر از ۵ دقیقه → یک alert ادغام‌شده؛ فاصله‌ی بیشتر از ۵ دقیقه → دو alert؛ فاصله‌ی دقیقاً ۵ دقیقه (مرز ≤)؛ استقلال بین قوانین و دستگاه‌های مختلف |
| **Idempotency** | اجرای دوباره‌ی همان فایل که تعداد سطرها را تغییر نمی‌دهد؛ اجرای دوم با یک خوانش دیررس که episode را تغییر می‌دهد → alert به‌روز می‌شود، نه تکثیر |
| **Aggregation** | فقط acceptable شمرده می‌شود؛ مرزهای `[from, to)`؛ bucketهای خالی؛ bucket ناقص آخر؛ ورودی نامعتبر → 400 |
| End-to-end | اجرا روی `readings.jsonl` واقعی و assert روی اعداد گزارش: 2150 خط، 1 malformed، 8 invalid و 38 duplicate |

---

## ۹. معیارهای موفقیت

- ✅ همه‌ی ۱۱ deliverable سند پیاده‌سازی و در README پوشش داده شده‌اند.
- ✅ گزارش پردازش روی داده‌ی واقعی دقیقاً با پروفایل §3 منطبق است.
- ✅ اجرای دوم هیچ سطر جدیدی در هیچ جدولی نمی‌سازد.
- ✅ خروجی SustainedAbove و alertها برای ورودی مرتب و shuffle‌شده یکسان است.
- ✅ افزودن یک عملگر نمونه (مثلاً `SustainedBelow`) بدون تغییر هیچ فایل ارزیابی موجود ممکن است.
- ✅ `dotnet test` سبز است و پوشش Domain حدود ۹۰٪ یا بیشتر است.
- ✅ تاریخچه‌ی Git حدود ۱۵ تا ۲۵ commit معنادار و تدریجی دارد.

---

## ۱۰. برنامه‌ی زمانی (۲ روز)

| بازه | کار | commit نمونه |
|---|---|---|
| روز ۱ — صبح | اسکلت solution، مدل دامنه، parser و validation با تست | `feat(domain): reading model and validation` |
| روز ۱ — ظهر | dedup، rule model و loader، عملگرهای stateless و registry | `feat(rules): operator registry with stateless operators` |
| روز ۱ — عصر | SustainedAbove (batch)، classifier و تست‌های out-of-order | `feat(rules): SustainedAbove with event-time episodes` |
| روز ۲ — صبح | alerting با cooldown، SQLite/EF، کلیدها و idempotency با تست | `feat(alerts): cooldown dedup` · `feat(infra): idempotent persistence` |
| روز ۲ — ظهر | API تجمیع، گزارش پردازش و logging | `feat(api): bucketed aggregates` |
| روز ۲ — عصر | تست E2E، README (تصمیم‌ها، trade-offها، افشای ابزار AI) و پاک‌سازی | `docs: README with design decisions` |

---

## ۱۱. ریسک‌ها

| ریسک | اثر | کاهش |
|---|---|---|
| `rules.json` واقعی معنای «شرط تخلف در برابر شرط سلامت» را مشخص کند و با فرض ما فرق کند | بالا | فرض در یک نقطه متمرکز است و تست‌ها پارامتری‌اند |
| تعریف duration (از اولین تا آخرین خوانش بالا، در برابر «تا خوانش بعدی») با برداشت ارزیاب فرق کند | متوسط | تعریف صریح در README و تست مرزی |
| ادغام cooldown از `endTs` در برابر `startTs` | متوسط | قابل تنظیم و مستند |
| تشخیص sentinel به‌عنوان invalid در برابر violation | متوسط | بازه‌ها در config و توضیح در README |
| کمبود زمان | متوسط | اولویت‌بندی MoSCoW: API‌های اضافی (`/alerts`, `/readings`) و Docker «Could» هستند |

---

## ۱۲. سؤالات باز (نیازمند تصمیم یا داده)

| # | سؤال | پیشنهاد پیش‌فرض |
|---|---|---|
| **Q1** | فایل `rules.json` کجاست؟ فقط `readings.json` در دسترس است | دریافت فایل. تا آن موقع یک `rules.json` نمونه بر اساس پروفایل داده ساخته می‌شود |
| **Q2** | sentinelها (`1e6`، `-9999`) و فشار منفی `-3.2` invalid هستند یا violation؟ | sentinel و غیرفیزیکی → **invalid** با بازه‌های config. فشار منفی → invalid (فشار مطلق) |
| **Q3** | آیا قوانین شرط تخلف هستند یا شرط سلامت؟ | **شرط تخلف**، یکدست با SustainedAbove |
| Q4 | قانون نامعتبر در `rules.json` باید skip شود یا fail-fast؟ | Skip با Error log و شمارش |
| Q5 | مقایسه‌ی `deviceId` و `metric` case-sensitive باشد؟ | بله، با trim |
| Q6 | آیا gap بزرگ episode را قطع می‌کند؟ | خیر (فقط افت زیر آستانه). `maxGapSeconds` اختیاری برای آینده |
| Q7 | آیا خوانش‌های episode پایدار unacceptable حساب می‌شوند یا فقط alert می‌سازند؟ | هر دو: alert ساخته می‌شود و خوانش‌های episode واجد شرایط unacceptable می‌شوند |
| Q8 | cooldown از `endTs` یا `startTs` هشدار قبلی سنجیده شود؟ | از `endTs` |
| Q9 | نسخه‌ی .NET 8 باشد یا 10؟ | .NET 8 LTS، مگر اینکه SDK 10 نصب باشد |

---

## پیوست — تعاریف

- **Episode**: بازه‌ای پیوسته در event time که مقدار سری در آن به‌طور اکید بالای آستانه است.
- **Qualifying episode**: episodeی با مدت ≥ `durationSeconds`.
- **Alert**: نماینده‌ی یک یا چند qualifying episode که با cooldown ادغام شده‌اند.
- **Event time**: زمان `ts` خود خوانش، در برابر processing time که ترتیب پردازش است.
