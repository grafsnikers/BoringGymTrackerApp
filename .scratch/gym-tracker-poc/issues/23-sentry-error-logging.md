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