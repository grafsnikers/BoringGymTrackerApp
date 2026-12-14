# Map: GymTracker на gh-pages

Labels: wayfinder:map

## Destination

Путь до хостинга GymTracker на GitHub Pages полностью распутан: все решения по хостингу приняты (топология, URL, деплой, deep links, состав репо), и сессия-исполнение может реализовать хостинг, ничего не решая заново. Финиш — **решения/спецификация**, не задеплоенное приложение: создание репо и запуск workflow — исполнение (итоговая спецификация + task-чеклист владельца).

## Notes

- Domain: личный трекер силовых тренировок (контекст — карта `.scratch/gym-tracker-poc/map.md`); приложение — Blazor WebAssembly (.NET 11), данные — JSON в **приватном** репо через Contents API (fine-grained PAT в localStorage).
- Трекер: local-markdown (`.scratch/gh-pages-hosting/`).
- Решения владельца (чартинг 2026-12-14, grilling-раунды 1–2):
  - **Топология**: код — публичный репо `<логин>.github.io`, весь solution как есть, **включая `.scratch/`** (владелец принял публичность внутренних заметок, раунд 2 Q1=б); данные — существующий приватный репо без изменений (owner/repo настраивается в приложении, привязки к коду нет).
  - **URL**: корень `https://<логин>.github.io/` — `<base href="/">` остаётся как есть, подпутей нет.
  - **Деплой**: GitHub Actions — push → `dotnet publish` → `actions/deploy-pages` (официальный artifact-путь), не ручной push ветки `gh-pages`.
  - **Deep links**: копия `index.html` → `404.html` в артефакте деплоя (решение принято, раунд 2 Q2=а; механику подтвердит тикет 01).
  - **Финиш карты** — решения, не исполнение (раунд 1 Q1=а).
- Ограничения среды: gh CLI не установлен, токена GitHub у агентов нет — создание репо и включение Pages = HITL-чеклист владельца (тикет 03); проверка деплоя — сборкой и HTTP-запросом к публичному URL (открывается без токена).
- У репозитория нет remote — research-находки записываются файлами в каталоге трекера (ветка `research/<name>` и push невозможны, адаптация канона wayfinder).
- Skills: research (тикет 01), grilling/domain-modeling (тикет 02).

## Decisions so far

- [Research: механика деплоя .NET 11 Blazor WASM на GitHub Pages](issues/01-research-pages-dotnet11.md): .NET 11 на `ubuntu-latest` есть (предустановлен SDK 11.0.100; latest канала 11.0.101; `setup-dotnet@v6` + `11.0.x`/ga) — **fallback «publish локально» не нужен**; канонический паттерн — `upload-pages-artifact@v5` + `deploy-pages@v5`, `permissions: pages: write, id-token: write`, `environment: github-pages` (официальный пример для dotnet publish — static.yml в dotnet/blazor-samples); **`_nojekyll` не нужен** (artifact-деплой не гоняет Jekyll); `404.html` отдаётся со статусом 404 (эмпирически, доки не документируют), паттерн «копия `index.html` → `404.html`» для WASM-SPA работает; артефакт — `publish/wwwroot`, fingerprint резолвится в plain `blazor.webassembly.js`; `StaticWebAssetSpaFallbackEnabled` — серверный механизм, на Pages нулевой эффект; **PWA с корня работает без ограничений** (Chrome-install требует service worker — отдельная цель, не блокер). Готовый черновик workflow — в конце [research-pages-dotnet11.md](research-pages-dotnet11.md); ветка-триггер помечена `<DEFAULT_BRANCH>` — ждёт тикета 03.

## Открытые тикеты

- [Task: создать репо `<логин>.github.io` и включить Pages](issues/03-task-create-pages-repo.md) (task, HITL): **фронтир** — чек-лист владельца (репо он создаёт сам, см. Comments).
- [Grilling: спецификация workflow деплоя и верификация](issues/02-grilling-workflow-spec.md) (grilling, HITL): blocked by 03 (01 — resolved).

## Not yet specified

- **Ветка**: какая ветка станет дефолтной в публичном репо и какой триггер у workflow (локально — `master`; «main branch for PRs» в настройках сессии — `main`; в черновике workflow — `<DEFAULT_BRANCH>`) — точно сформулировать можно после тикета 03 (состояние репо).

## Out of scope

- Свой домен / CNAME: выбран корневой URL github.io (решение владельца, раунд 2 Q3=а).
- Изменения data-репо и логики данных приложения (CRUD, синхронизация, CORS): хостинг их не касается — Contents API работает из любого origin (CORS api.github.com подтверждён live в POC-исследовании).
- Pages на приватном репо / платный план GitHub: отклонено топологией (раунд 1 Q2=а).
- Локальный запуск POC (`dotnet run` из `src/GymTracker`): продолжает работать как есть, миграция на хостинг не планируется.