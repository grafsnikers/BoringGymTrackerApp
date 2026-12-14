# Research: механика деплоя .NET 11 Blazor WASM на GitHub Pages

Labels: wayfinder:research
Type: research
Status: resolved
Blocked by: —
AFK: да (research-сабагент, Skill tool → "research")

## Question

Факты, от которых зависит спецификация workflow (тикет 02). Источники — только первичные (документация GitHub, docs.microsoft.com/dotnet, репозитории actions), каждый факт со ссылкой и датой проверки:

1. **.NET 11 SDK на Actions runners**: доступен ли 11.x на `ubuntu-latest` (предустановлен? через `actions/setup-dotnet` с какой версии); актуально на 2026-12.
2. **Официальный паттерн деплоя статического сайта на Pages через Actions**: актуальные majors `actions/upload-pages-artifact` и `actions/deploy-pages`; обязательные `permissions: pages: write, id-token: write` и `environment`; канонический пример workflow для `dotnet publish`-вывода.
3. **Jekyll и `_nojekyll`**: нужен ли на Actions-based деплое (вывод publish содержит каталоги `_framework/`, `_content/` с подчёркиванием); отличие от branch-based (ветка `gh-pages`).
4. **`404.html` и SPA**: как GitHub Pages отдаёт `404.html` на несуществующий путь (код состояния, заголовки); работает ли паттерн «копия index.html → 404.html» для Blazor WASM с client-side роутером и `<base href="/">` в корне.
5. **Publish-специфика Blazor WASM (.NET 11)**: точная структура выходного каталога `dotnet publish` (что класть в artifact); fingerprinting `blazor.webassembly#[.{fingerprint}].js` в index.html — что генерируется при publish; влияние `StaticWebAssetSpaFallbackEnabled` и `OverrideHtmlAssetPlaceholders` (см. `src/GymTracker/GymTracker.csproj`) на статический хостинг.
6. **PWA с корня Pages**: что specially про `manifest.webmanifest` / `apple-touch-icon` на `https://<логин>.github.io/` (scope, HTTPS автоматический) — есть ли ограничения, требующие решений.

## Результат

Markdown-файл `.scratch/gh-pages-hosting/research-pages-dotnet11.md` (конвенция POC-карты: research-доки в каталоге effort'а; ветку `research/<name>` не заводим — у репозитория нет remote). Этот тикет: `Status: resolved` + `## Answer` с gist и ссылкой на файл; контекстная строка в `Decisions so far` карты — добавляет сессия, получившая уведомление о завершении.

## Answer

Находки: [research-pages-dotnet11.md](../research-pages-dotnet11.md) (все источники проверены 2026-12-14; в конце — готовый черновик `.github/workflows/pages.yml` и чек-лист живого сайта).

1. **.NET 11 на runners — есть**: `ubuntu-latest` = Ubuntu 26.04, предустановлен SDK 11.0.100; latest SDK = 11.0.101 (канал active, EOL 2028-11); в workflow — `actions/setup-dotnet@v6` + `dotnet-version: '11.0.x'`, `dotnet-quality: 'ga'` (паттерн официального примера .NET-команды).
2. **Канонический паттерн подтверждён**: majors — checkout v7, configure-pages v6, upload-pages-artifact v5, deploy-pages v5; обязательны `permissions: pages: write, id-token: write` и `environment: github-pages` (создаётся автоматически); пример именно для `dotnet publish` — `.github/workflows/static.yml` в dotnet/blazor-samples; предусловие HITL: Pages → Source = GitHub Actions.
3. **`_nojekyll` не нужен**: Jekyll гоняется только для branch-based источника; artifact-деплой (наш путь) отдаёт файлы как есть, `_framework/` безопасно. Совет доков .NET про `.gitattributes *.js binary` — тоже только для branch-based.
4. **`404.html` отдаётся со статусом 404** (эмпирически: docs.github.com и mathiasbynens.be; доки статус не документируют). Для WASM-SPA это работает: полное содержимое index.html рендерится, роутер берёт URL из location. Следствие: SW с такой страницы не зарегистрировать (спецификация требует 2xx) — нерелевантно, SW в проекте нет.
5. **Publish**: артефакт = `bin/Release/net11.0/publish/wwwroot` (RID `browser-wasm`, trimming по умолчанию; путь — как в официальном примере, подтвердить первой сборкой). Fingerprint в publish-HTML резолвится в plain `blazor.webassembly.js` (файл и fingerprinted-вариант в артефакте есть). `OverrideHtmlAssetPlaceholders=true` и `StaticWebAssetSpaFallbackEnabled=true` — дефолты шаблона .NET 11; SpaFallback — серверный механизм (endpoint-манифест), на Pages нулевой эффект, deep links покрывает 404.html.
6. **PWA с корня — без ограничений**: HTTPS на github.io автоматический; manifest/apple-touch-icon работают от `<base href="/">`; MIME `application/manifest+json` поддерживается. Единственный факт (не блокер): Chrome/Android не предложит установку без service worker — отдельная цель, если понадобится.

## Comments