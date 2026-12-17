# Логгирование ошибок пользователей: GlitchTip (Sentry-protocol)

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Иногда у пользователей случаются ошибки — нужно куда-то их логгировать, бесплатно.
Изначально выбирался Sentry, но у владельца не заработал — перешли на GlitchTip
(Sentry-protocol совместимый, клиент — тот же Sentry .NET SDK). Логировать и
незапланированные .NET-исключения, и ошибки GitHub API / автосохранения.**

## Решение

- Пакет `Sentry.AspNetCore.Blazor.WebAssembly` 7.1.0 (lib/net11.0 — совместим с .NET 11).
- `Program.cs`: `builder.UseSentry(options => …)`. DSN — из `Services/SentryConfig.Dsn`
  (GlitchTip DSN; пустая строка = отправка выключена). `Release`/`Environment` проставляются,
  `SendDefaultPii=false`, `DisableSentryHttpMessageHandler=true` (иначе каждый 404/401
  от GitHub API шумел бы в трекере).
- `Services/ErrorReporter` — единая точка отправки:
  - `IsReportable` отсеивает «ожидаемые» ветки UI (`GithubNotConfiguredException`,
    `GithubNotFoundException` — пустой репо/нет файла — не сбои);
  - `LevelFor`: network / rate-limit / throttling → `Warning`, прочее → `Error`;
  - `Report` — no-op, если `SentrySdk.IsEnabled == false` (unit-тесты, локальный запуск без DSN).
- `GitHubClient` репортит в трёх точках: обёртка `EnsureSuccessAsync` (типизированные
  HTTP-ошибки), `SendAsync` (сеть → Warning), catch «битого файла» в `ListWorkoutsAsync`.
- Незапланированные .NET-исключения (в т.ч. из рендера Blazor) ловит сам integration-пакет.

## Verification

- Build 0/0; 351/351 тестов (345 старых + 6 новых `ErrorReporterTests`).
- Хост стартует, `GET /` → 200.
- **End-to-end с реальным GlitchTip DSN (2026-12-17):** CORS preflight `/api/30764/envelope/`
  → 200 + `access-control-allow-origin: *`; прямой POST envelope → 200 + `{"id":"…"}`;
  Sentry .NET SDK (console, Debug) → `HttpTransport: Envelope … successfully sent`
  (platform `csharp`, release `gymtracker-poc`). Тестовые события `glitchtip-test-from-agent`
  и `glitchtip-curl-test` отправлены в проект владельца.

## Handoff владельцу

- DSN уже вшит в `SentryConfig.cs`. Push в `master` — руками владельца (агенту пушить запрещено).
- После деплоя: воспроизвести ошибку (неверный токен на «Настройках») → GlitchTip → Issues.
- Пошагово: `.scratch/gym-tracker-poc/sentry-setup.md`.

## Реальный инцидент: GlitchTip issue 9274993 (2026-12-17)

Первое боевое событие после включения логгирования — `KeyNotFoundException:
GymTracker.Models.Exercise` в `Record.BuildRenderTree`, culprit `/record`,
release `gymtracker-poc-b59214d`, environment Production, 1 событие.

**Диагноз (по коду; событие повторить не удалось — без токена/репо).** В
`/record` поля ввода лежат в `Dictionary<Exercise, SetInputs>` (тикет 21, S6).
Инвариант «у каждого упражнения в `_workout.Exercises` есть запись в
`_inputs`» держался на синхронных парах Clear+Add (`ApplyStoredWorkouts`) и
Add+Add (`AddExerciseAsync`), но в `AddExerciseAsync` запись `_inputs[added]`
шла **после** `await Analytics.TrackOnceAsync(...)`: `StateHasChanged` от
автосейвера (`_autosaver.StateChanged += StateHasChanged`, Pending —
синхронно из `NotifyChanged`) мог отрендерить карточку нового упражнения до
записи полей → `_inputs[exercise]` в `@bind` → KeyNotFound → blazor-error-ui.
Альтернативные пути расходжения инварианта (перезаполнение тела при refresh,
`UpdateMirrorAfterSaveAsync`) кодом не подтвердились: в обеих ветках
`ApplyStoredWorkouts` Clear+Add атомарны. Маркеры сходятся с первым сценарием:
`user.id` задан (Settings сохранены → кеш `WorkoutCacheStore` непустой),
navigation `/record → /history → /settings → /record` (настройки меняли →
первое упражнение дня добавлялось на свежей странице), время ≈ 13:17:47 —
через секунду после первого перехода.
Вторичный дефект того же класса: `_inputs[exercise]` в `AddSet`/`StepWeight`/
`StepReps` — прямой indexer, падающий при любом нарушении инварианта.

**Фикс (task, 2026-12-17).**
- `InputsFor(exercise)` — lazy init записи в `_inputs`; все чтения (markup
  `@bind`, `AddSet`, `StepWeight`, `StepReps`) идут через него — рендер не
  падает никогда, даже если инвариант нарушится.
- `AddExerciseAsync`: запись `_inputs[added]` — ДО `Exercises.Add` и до любых
  await-ов.
- `Models/Workout.cs`: `<remarks>` у `Exercise` — почему Equals/GetHashCode
  остаются ссылочными (value-based склеил бы `Clone` и оригинал в один ключ
  словаря полей ввода). Тест `WorkoutCloneTests`: клон не равен оригиналу как
  ключ, запись оригинала не затирается.
- Дедуп: ручной клон упражнения в `ApplyStoredWorkouts` → `Exercise.Clone`
  (общий код тикета 20 S3, поведение идентично).

**Верификация:** build 0/0, 362/362 теста (361 + 1 новый). Headless-смоун
`/record` без токена: страница рендерится, «+ Добавить упражнение» → карточка
с полями, вес 60 + повторы 8 → «+ Подход» → «60 кг × 8 повторов», поля
предзаполнены — .NET-ошибок консоли нет. (HTTP 400 на `gateway.umami.is/api/send`
— Umami best-effort, к фиксу отношения не имеет; на старом коде был бы тем же.)

**Урок:** логгирование окупилось — событие пришло с точным стеком
(`BuildRenderTree` + `get_Item(Exercise)`), по которому дефект опознан за
одну сессию.