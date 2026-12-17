# Error-monitoring: GlitchTip (Sentry-protocol)

Клиент — официальный **Sentry .NET SDK** (`Sentry.AspNetCore.Blazor.WebAssembly` 7.1.0,
`builder.UseSentry` в `Program.cs`). Сервер — **GlitchTip** (Sentry-protocol совместимый,
бесплатный hosted https://app.glitchtip.com). Sentry-аккаунт не нужен — GlitchTip принимает
те же DSN/SDK-вызовы.

> DSN публичен by design — вшит в клиент на GitHub Pages. protect от мусора — в шаге «Защита».

## Что уже сделано (код)

- `src/GymTracker/Services/SentryConfig.cs` — `Dsn` ( GlitchTip DSN) и `Release`.
  Пустая строка = отправка выключена.
- `Release` — метка версии сборки (уникальна на коммит): MSBuild-свойство
  `SentryRelease` → `AssemblyMetadata` → `SentryConfig.Release`; `pages.yml`
  передаёт `-p:SentryRelease=gymtracker-poc-<короткий SHA>`, локальная сборка —
  `gymtracker-poc` (он же фолбэк, если метаданные не вшиты). События в GlitchTip
  фильтруются по релизу = коррелируются с конкретным деплоем.
- `Program.cs` — `builder.UseSentry(...)`: `SendDefaultPii=false`,
  `DisableSentryHttpMessageHandler=true` (иначе каждый 404/401 от GitHub API шумел бы).
- `Services/ErrorReporter.cs` — единая точка: отсеивает «ожидаемые» ветки
  (нет токена/репо, 404 пустого репо), выставляет уровень (network/rate-limit/throttle →
  Warning, прочее → Error), no-op если SDK не инициализирован (тесты).
- `GitHubClient` репортит в 3 точках: обёртка `EnsureSuccessAsync`, `SendAsync` (сеть),
  catch битого файла в `ListWorkoutsAsync`.
- Незапланированные .NET-исключения (рендер Blazor и пр.) ловит сам integration-пакет.

## Проверено end-to-end (2026-12-17, с реальным DSN)

- CORS preflight `OPTIONS /api/30764/envelope/` → `200`,
  `access-control-allow-origin: *` — браузерный SDK может слать.
- Прямой `POST` envelope → `200` + `{"id":"…"}` — GlitchTip принял.
- Sentry .NET SDK (console, `Debug=true`) → `HttpTransport: Envelope … successfully sent`,
  platform `csharp`, release `gymtracker-poc` — событие ушло и принято.
- Build 0/0, 351/351 тестов; хост стартует (`GET /` → 200).

## Как проверить, что события доходят (после деплоя)

1. Запушить в `master` руками → `.github/workflows/pages.yml` деплоит на GitHub Pages.
2. Открыть https://grafsnikers.github.io/BoringGymTrackerApp/, воспроизвести ошибку —
   например, на «Настройках» ввести неверный токен → «Проверить» (`GithubAuthException`).
3. GlitchTip → проект → **Issues** — событие появляется за ~1 мин.
   (Тестовые события `glitchtip-test-from-agent` / `glitchtip-curl-test` уже были отправлены —
   их можно найти/удалить в Issues.)

## Защита от мусора (рекомендуется)

DSN публичен, поэтому в GlitchTip → проект → **Settings / Inbound Filters** (если доступно
на тарифе) включить фильтр по **Releases**; лимит Free-tier GlitchTip и так режет сам.

## Что НЕ покрыто (осознанно)

- JS-ошибки (`window.onerror` / unhandledrejection) — их не ловит .NET-SDK; инлайн-скрипты
  `index.html` защищены try/catch, некритично.
- Breadcrumb-и (навигация/действия) — для точечной диагностики; можно добавить
  `ErrorReporter.Breadcrumb` при необходимости.

## Смена DSN / отключение

Правка `SentryConfig.Dsn` → коммит → push в `master`. Пустая строка — полностью выключить
отправку (приложение работает как раньше).