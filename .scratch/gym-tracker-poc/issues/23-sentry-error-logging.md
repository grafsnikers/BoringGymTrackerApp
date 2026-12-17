# Логгирование ошибок пользователей: Sentry (бесплатный tier)

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Иногда у пользователей случаются ошибки — нужно куда-то их логгировать, бесплатно. Выбран Sentry (бесплатный tier: 5k событий/мес). Логировать и незапланированные .NET-исключения, и ошибки GitHub API / автосохранения.**

## Решение

- Пакет `Sentry.AspNetCore.Blazor.WebAssembly` 7.1.0 (lib/net11.0 — совместим с .NET 11).
- `Program.cs`: `builder.UseSentry(options => …)`. DSN — из `Services/SentryConfig.Dsn` (константа; пустая строка = Sentry выключен, приложение работает как раньше). `Release`/`Environment` проставляются, `SendDefaultPii=false`, `DisableSentryHttpMessageHandler=true` (иначе каждый 404/401 от GitHub API шумел бы в Sentry).
- `Services/ErrorReporter` — единая точка отправки:
  - `IsReportable` отсеивает «ожидаемые» ветки UI (`GithubNotConfiguredException`, `GithubNotFoundException` — пустой репо/нет файла — не сбои);
  - `LevelFor`: network / rate-limit / throttling → `Warning`, прочее → `Error`;
  - `Report` — no-op, если `SentrySdk.IsEnabled == false` (unit-тесты, локальный запуск без DSN).
- `GitHubClient` репортит в трёх точках: обёртка `EnsureSuccessAsync` (типизированные HTTP-ошибки), `SendAsync` (сеть → Warning), catch «битого файла» в `ListWorkoutsAsync`.
- Незапланированные .NET-исключения (в т.ч. из рендера Blazor) ловит сам integration-пакет.

## Verification

- Build 0/0; 351/351 тестов (345 старых + 6 новых `ErrorReporterTests`).
- Хост стартует, `GET /` → 200 (empty DSN не роняет старт).
- End-to-end отправку в Sentry не проверял (нет DSN/аккаунта) — заводит владелец, см. `.scratch/gym-tracker-poc/sentry-setup.md`.

## Handoff владельцу

1. Завести проект Sentry и получить DSN — пошагово в `sentry-setup.md`.
2. Вставить DSN в `src/GymTracker/Services/SentryConfig.cs` (`Dsn`).
3. Push в `master` — руками владельца (агенту пушить запрещено).