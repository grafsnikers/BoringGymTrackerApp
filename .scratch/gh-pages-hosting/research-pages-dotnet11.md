# Research: деплой Blazor WASM .NET 11 на GitHub Pages через GitHub Actions

Тикет: `issues/01-research-pages-dotnet11.md`. Дата проверки: **2026-12-14**.
Метод: первичные источники — `api.github.com` / `raw.githubusercontent.com` (docs.github.com как домен недоступен из среды, но сам документированный контент — открытый репозиторий `github/docs`, ветка `main`; ссылки даются на canonical-домен и на raw-источник), learn.microsoft.com (дошлифовано), `api.nuget.org`, `builds.dotnet.microsoft.com`, плюс **локальные артефакты SDK 11.0.101** (targets, статические манифесты проекта) и живые HTTP-пробы.

## 1. .NET 11 SDK на Actions runners

**Ответ: да, 11.x есть и предустановлен, и через `actions/setup-dotnet`.**

- `ubuntu-latest` сейчас = **Ubuntu 26.04** (миграция завершена; в таблице images репозитория runner-images `ubuntu-latest` и `ubuntu-26.04` — одна строка).
  Источник: https://github.com/actions/runner-images (README, таблица Available Images; raw: https://raw.githubusercontent.com/actions/runner-images/main/README.md), проверено 2026-12-14, репо обновлён в тот же день.
- В образе Ubuntu 26.04 предустановлен **.NET Core SDK 11.0.100** (список: 8.0.x, 9.0.x, 10.0.x, 11.0.100).
  Источник: раздел «.NET Tools» в https://github.com/actions/runner-images/blob/main/images/ubuntu/Ubuntu2404-Readme.md (для 26.04: https://github.com/actions/runner-images/blob/main/images/ubuntu/Ubuntu2604-Readme.md), строка 153: «.NET Core SDK: … 10.0.404, 11.0.100». Проверено 2026-12-14.
- Локальный SDK проекта — 11.0.101; это **актуальный releases.json-канал 11.0** (`latest-sdk: 11.0.101`, канал active, EOL 2028-11-14).
  Источник: https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json и .../11.0/releases.json, проверено 2026-12-14.
- `actions/setup-dotnet` **v6.1.0** (latest, 2026-11-03) поддерживает `dotnet-version: '11.0.x'` (latest patch канала, включая prerelease — уточняется `dotnet-quality: 'ga'`) и синтаксис feature band `11.0.1xx`. README предупреждает: без `global.json` используется latest установленный (включая предустановленный) SDK.
  Источник: https://github.com/actions/setup-dotnet (README; latest release v6.1.0 от 2026-11-03 через api.github.com), проверено 2026-12-14.
- Официальный workflow-пример самой .NET-команды (Xref Generator, `dotnet publish` → Pages) использует именно `setup-dotnet@v6.1.0` с `dotnet-version: '11.0.x'`, `dotnet-quality: 'ga'`.
  Источник: https://github.com/dotnet/blazor-samples/blob/main/.github/workflows/static.yml, проверено 2026-12-14.

**Вывод**: fallback «publish локально» не нужен; в workflow достаточно `setup-dotnet@v6` + `dotnet-version: '11.0.x'` (явный шаг надёжнее расчёта на предустановленный 11.0.100).

## 2. Официальный паттерн деплоя на Pages через Actions

**Ответ: канонический паттерн подтверждён; актуальные majors — upload-pages-artifact v5, deploy-pages v5, configure-pages v6, checkout v7.**

- Актуальные релизы (проверено 2026-12-14 через api.github.com):
  | Action | Latest | Дата |
  |---|---|---|
  | `actions/checkout` | v7.0.1 | 2026-07-20 |
  | `actions/setup-dotnet` | v6.1.0 | 2026-11-03 |
  | `actions/configure-pages` | v6.0.0 | 2026-03-25 |
  | `actions/upload-pages-artifact` | v5.0.0 | 2026-04-10 |
  | `actions/deploy-pages` | v5.0.1 | 2026-09-01 |
- Обязательные `permissions` для deploy-job: **`pages: write`, `id-token: write`** (id-token — OIDC-claim о ветке для проверки branch protection; страницы: write — право создавать deployment через API). Плюс `contents: read` для checkout.
  Источник: https://github.com/actions/deploy-pages (README, «Security Considerations»), проверено 2026-12-14.
- `environment: name: github-pages` (+ `url: ${{ steps.deployment.outputs.page_url }}`) — рекомендованное имя; окружение `github-pages` создаётся автоматически, если его нет.
  Источник: https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site (raw: github/docs, `content/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site.md`), проверено 2026-12-14.
- Общий поток из доков: push в default branch → checkout → build → upload-pages-artifact → deploy-pages (deploy-job отдельно, с `needs` и permissions).
  Тот же источник.
- Канонический пример именно для `dotnet publish`: https://github.com/dotnet/blazor-samples/blob/main/.github/workflows/static.yml (single-job, permissions contents:read/pages:write/id-token:write, concurrency group "pages" cancel-in-progress: false; шаги: checkout@v7.0.1 → setup-dotnet@v6.1.0 ('11.0.x', ga) → `dotnet publish -c Release` → rewrite base href (только для подпутей; **нам не нужен**, корень) → configure-pages@v6 → upload-pages-artifact@v5 (`path: …/publish/wwwroot`) → deploy-pages@v5.0.1). Проверено 2026-12-14.
- Нюанс версий: README примеров `actions/deploy-pages` и `actions/upload-pages-artifact` на `main` всё ещё показывают `@v4`/`@v3` (README отстал), но starter-workflows `pages/static.yml` уже использует `deploy-pages@v5`; актуальный major — **v5** (v5.0.0 — 2026-03-25; changelog v5.0.0 — обвязка вокруг Node 24, без breaking для consumer-YAML). Проверено 2026-12-14.
- Предусловие (HITL, тикет 03): в настройках репо **Pages → Source = GitHub Actions**; workflow при этом просто должен лежать в репо и стартовать на push в default branch (Source с конкретным workflow не связывает).
  Источник: configuring-a-publishing-source… (цитированный выше raw). Проверено 2026-12-14.
- `actions/configure-pages` нужен только для «включить Pages из workflow»/конфигурации статик-генераторов (CNAME, base URL и т.п.); на уже настроенный artifact-деплой не обязателен, но безвреден и есть во всех шаблонах.
  Источник: https://github.com/actions/configure-pages (README). Проверено 2026-12-14.

## 3. Jekyll и `_nojekyll`

**Ответ: для Actions-based (artifact) деплоя `_nojekyll` НЕ нужен; он нужен только branch-based.**

- Доки: «If you publish your site from a source branch, GitHub Pages will use Jekyll to build your site by default… disable the Jekyll build process by creating an empty file called `.nojekyll`». Jekyll-конвейер привязан к branch-source; artifact-деплой отдаёт загруженные файлы как есть.
  Источник: https://docs.github.com/en/pages/getting-started-with-github-pages/creating-a-github-pages-site (raw: `content/pages/getting-started-with-github-pages/creating-a-github-pages-site.md`, строка 69), проверено 2026-12-14.
- Практически значимо это было для branch-based пути, куда коммитят **build-артефакты** (там `_framework/`, `_content/` молча съедаются Jekyll). Мы деплоим artifact'ом: Jekyll не запускается вообще, подчёркивание в `_framework/` безопасно.
- Отсюда же не применим и совет доков .NET про `.gitattributes` с `*.js binary` (CRLF→LF ломает хэши): он про commit собранных JS-ассетов в git; у нас ассеты собираются заново на runner'е в workflow.
  Источник: https://learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/webassembly/github-pages (raw: dotnet/AspNetCore.Docs, `aspnetcore/blazor/host-and-deploy/webassembly/github-pages.md`, ms.date 2025-11-11, moniker >= aspnetcore-10.0), проверено 2026-12-14.
- Решение: `.nojekyll` в артефакт не кладём (не нужен). Если когда-нибудь перейдём на branch-based `gh-pages` — тогда обязателен.

## 4. `404.html` и SPA deep links

**Ответ: Pages отдаёт содержимое `404.html` со статусом 404 (не 200); паттерн «копия index.html → 404.html» для Blazor WASM с `<base href="/">` в корне РАБОТАЕТ.**

- Механика: любой несуществующий путь → Pages ищет `404.html` в корне деплоя и отдаёт его **с HTTP-статусом 404**. Эмпирически (2026-12-14, живые пробы):
  - `https://docs.github.com/en/xyz-not-real-page` → `HTTP/1.1 404 Not Found`, тело — кастомная страница «404 - GitHub Docs» (сайт деплоится через Actions из github/docs);
  - `https://mathiasbynens.be/xyz-not-real-page` (GitHub Pages + Apache error page) → `404 Not Found`, тело — кастомная страница сайта.
  Доки статус не документируют (только «display a custom 404 page»: https://docs.github.com/en/pages/getting-started-with-github-pages/creating-a-custom-404-page-for-your-github-pages-site, проверено 2026-12-14) — вывод по живым пробам.
- Почему это нормально для WASM-приложения: deep link `/workouts/5` получает **полное содержимое index.html** (те же `<base href="/">`, скрипты, CSS), браузер рендерит его как обычную страницу, Blazor-роутер читает URL из location и показывает нужный роут. Статус 404 на rendering не влияет.
- Единственное следствие статуса 404: **service worker с такой страницы не зарегистрировать** — по спецу W3C регистрация требует ok-status (2xx) ответа на document-запрос («bad import script response» / не-ok status → TypeError). У GymTracker service worker'а нет (grep по `src/` — ноль вхождений; манифест без SW), так что сейчас это ни на что не влияет. **Если** тикет 02 когда-нибудь добавит SW — deep-link-страницы, загруженные через 404.html, останутся без SW-контроля; альтернатива паттерну «копия» — rafrex/spa-github-pages (404.html со redirect-скриптом на `/?p=…`), его рекомендует док .NET; но это лишняя сложность, решение владельца «копия» оставляем в силе.
  Источник: W3C Service Workers spec, `index.bs` (https://w3c.github.io/ServiceWorker/, raw: https://raw.githubusercontent.com/w3c/ServiceWorker/main/index.bs), проверено 2026-12-14; рекомендация rafrex — в github-pages.md доков .NET (цитирован выше).
- Реализация в workflow: `cp index.html 404.html` в артефактном каталоге после publish (404.html в артефакт кладём на месте index.html; `<base href="/">` и относительные пути разрешаются корректно, т.к. 404.html лежит в корне).

## 5. Publish-специфика Blazor WASM (.NET 11)

**Ответ: артефакт = содержимое `bin/Release/net11.0/publish/wwwroot`; fingerprint в publish-HTML подставляется в НЕ-fingerprinted имя; оба свойства из csproj — дефолты официального шаблона .NET 11; SpaFallback на Pages не работает.**

- **Структура publish**: standalone WASM с .NET 9+ публикуется под RID `browser-wasm` с `PublishTrimmed=true` по умолчанию (SDK 11.0.101: `Microsoft.NET.Sdk.BlazorWebAssembly.Current.props`, строки 16–22; подтверждено в `obj/project.assets.json` проекта — `"browser-wasm"`). Деплоящемуся содержимому соответствует **`bin/Release/net11.0/publish/wwwroot`** (index.html, `_framework/`, css, lib, manifest, иконки) — так uploading'ит свой artifact официальный пример .NET-команды (static.yml: `PUBLISH_DIR: BlazorWebAssemblyXrefGenerator/bin/Release/net10.0/publish/wwwroot` при SDK 11). Док формулирует так же: «copy the contents of the `wwwroot` folder to the static site host» (host-and-deploy/index.md, view=aspnetcore-11.0). В `bin/Release/net11.0/` (build, не publish) на месте лежат рантайм-файлы (`dotnet.js`, `dotnet.runtime.js`, `dotnet.native.js/wasm` — import map-стиль .NET 10+) плюс `wwwroot/`.
  Источники: https://learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/?view=aspnetcore-11.0 (raw: dotnet/AspNetCore.Docs `aspnetcore/blazor/host-and-deploy/index.md`), static.yml (выше), локальный SDK — проверено 2026-12-14. **Точный путь подтвердить первой сборкой workflow (или локальным publish в тикете 02/03).**
- **Fingerprinting** (`blazor.webassembly#[.{fingerprint}].js`): механизм — `OverrideHtmlAssetPlaceholders` (StaticWebAssets SDK target'ы `Microsoft.NET.Sdk.StaticWebAssets.HtmlAssetPlaceholders.targets`), при publish-проходе task вызывается с `IncludeOnlyHardFingerprintedModules="true"`. Эмпирически по артефактам lokального Release-сборки проекта (2026-12-14):
  - build-кандидат HTML: `<script src="_framework/blazor.webassembly.ik9e6sl1oe.js">` (fingerprint подставлен);
  - publish-кандидат HTML: `<script src="_framework/blazor.webassembly.js">` (plain-имя);
  - в staticwebassets-манифестах присутствуют оба файла (`blazor.webassembly.js` и `blazor.webassembly.<hash>.js`) + `.gz`-варианты; `.br` — нет.
  Т.е. плейсхолдер в publish резолвится в plain-имя, файл гарантированно в артефакте — работать будет; `BlazorFingerprintBlazorJs` включается автоматически при `OverrideHtmlAssetPlaceholders=true` (SDK `Microsoft.NET.Sdk.BlazorWebAssembly.6_0.targets:59`).
- **`OverrideHtmlAssetPlaceholders=true` и `StaticWebAssetSpaFallbackEnabled=true` — в точности дефолты официального шаблона .NET 11** `blazorwasm` (`ComponentsWebAssembly-CSharp.csproj` из `microsoft.dotnet.web.projecttemplates.11.0.11.0.1.nupkg`, проверено локально 2026-12-14): csproj GymTracker совпадает с шаблоном по этим свойствам. Ничего менять для хостинга не нужно.
- **`StaticWebAssetSpaFallbackEnabled`**: в SDK 11.0.101 (`Microsoft.NET.Sdk.StaticWebAssets.targets`, Target `ResolveStaticWebAssetsConfiguration`, строки 531–537) добавляет в манифест endpoints только запись `SpaFallback`: pattern `index.html` → replacement `{**fallback:nonfile}`, Order=int-max. Это **endpoint-манифест для серверного** static-web-assets middleware (dev-сервер `dotnet run` / ASP.NET Core): на статическом хосте исполнять его некому — **на Pages эффект нулевой**, deep links покрывает именно `404.html` (вопрос 4). Оставляем как есть (нужен для локальной разработки).
- Прочее: `.gz`-файлы в артефакте безвредны (Pages их не раздаёт как precompressed; документ .NET про Brotli/`decode.js` касается только `.br`-ассетов, которых у нас нет). Шрифт `<script type="importmap">` заполняется при build/publish; корень deployment'а — `<login>.github.io`, base-href-rewrite не нужен.

## 6. PWA с корня `<логин>.github.io`

**Ответ: ограничений, требующих решений, нет. HTTPS автоматический; manifest/apple-touch-icon с корня работают как есть.**

- HTTPS: сайты на `github.io`, созданные после 2016-06-15, отдаются **по HTTPS автоматически** (без настройки); Enforce HTTPS актуален в первую очередь для custom domain.Secure context для манифеста/PWA обеспечен из коробки.
  Источник: https://docs.github.com/en/pages/getting-started-with-github-pages/securing-your-github-pages-site-with-https (raw: `content/pages/getting-started-with-github-pages/securing-your-github-pages-site-with-https.md`, строка 22), проверено 2026-12-14.
- Manifest и иконки: относительные `href="manifest.webmanifest"`, `href="icon-192.png"` резолвятся от `<base href="/">` в корень origin — на user-site (`<логин>.github.io/`) всё в scope `/`, ограничений нет. MIME: Pages генерирует типы из mime-db; `application/manifest+json` → расширение `webmanifest` присутствует в mime-db (строка в `db.json`, проверено 2026-12-14) и доки говорят о 750+ поддерживаемых типов (creating-a-github-pages-site.md, «MIME types»). Манифест GymTracker (`start_url: "/"`, `scope: "/"`, `display: standalone`, иконка 192) валиден для iOS «На экран Домой» (требование `display=standalone` на iOS 16.4+ выполнено — см. комментарии в index.html).
- Единственный fakt об installability (не блокер, решение не требует): **Chrome/Android не предлагает «установить» PWA без service worker'а с fetch-handler**. В GymTracker SW нет; шаблон .NET 11 кладёт `service-worker.js` только при `--PWA` (параметр `PWA` по умолчанию **false** — template.json). Офлайн-кэш через SW в проекте не реализован и в scope хостинга не входит; iOS-«Домой» работает и без SW. Если installability на Android станет целью — это отдельный тикет (шаблонные `service-worker.js` + `service-worker.published.js` + `ServiceWorkerAssetsManifest`), с оговоркой из вопроса 4 (SW не регистрируется со страницы с 404-статусом).
- Мелочь на заметку (не требует действий): шаблон .NET 11 использует `start_url: "./"`/`id: "./"` и иконку 512; у проекта `"/"` и только 192 — на корневом origin обе вариации эквивалентны.

---

## Итог для спецификации workflow

Готово к переносу в тикет 02. Версии на 2026-12-14; теги `@vN` движутся — при Renovate/обновлениях сверять с releases.

```yaml
# .github/workflows/pages.yml
name: Deploy to GitHub Pages

on:
  push:
    branches: [<DEFAULT_BRANCH>]   # ветка-дефолт публичного репо — уточнить в тикете 03
  workflow_dispatch:

permissions:
  contents: read
  pages: write
  id-token: write

# Один деплой за раз; идущий не отменяем (иначе возможен неполный artifact).
concurrency:
  group: pages
  cancel-in-progress: false

jobs:
  deploy:
    runs-on: ubuntu-latest          # Ubuntu 26.04; SDK 11 предустановлен, но ставим явно
    environment:
      name: github-pages
      url: ${{ steps.deployment.outputs.page_url }}
    steps:
      - name: Checkout
        uses: actions/checkout@v7

      - name: Setup .NET
        uses: actions/setup-dotnet@v6
        with:
          dotnet-version: '11.0.x'
          dotnet-quality: 'ga'

      - name: Publish
        run: dotnet publish src/GymTracker -c Release -o publish

      - name: SPA fallback (копия index.html -> 404.html)
        run: cp publish/wwwroot/index.html publish/wwwroot/404.html

      - name: Setup Pages
        uses: actions/configure-pages@v6

      - name: Upload artifact
        uses: actions/upload-pages-artifact@v5
        with:
          path: publish/wwwroot

      - name: Deploy
        id: deployment
        uses: actions/deploy-pages@v5
```

Пояснения к черновику:

- **Команда publish**: `dotnet publish src/GymTracker -c Release` (только проект, не solution — в нём есть тестовый проект; publish solution'а потянул бы лишнее). Output в `publish/`; артефакт — `publish/wwwroot` (см. вопрос 5; если фактическая раскладка .NET 11 иная — поправить путь, проверив `ls publish` на первом прогоне).
- **404.html**: `cp` после publish, до upload. Отдельного репозиторного `wwwroot/404.html` не нужно (publish его всё равно не трогает, но дублировать источник не будем).
- **Без `.nojekyll`** (artifact-деплой не гоняет Jekyll), **без base-href rewrite** (корень origin), **без `.gitattributes *.js binary`** (ассеты не коммитятся).
- **HITL до первого запуска** (тикет 03): публичный репо `<логин>.github.io`, Settings → Pages → Source = **GitHub Actions**; после первого успешного run — Enforce HTTPS (для github.io включён по умолчанию, проверить).
- **Проверить на живом сайте**: (1) `https://<логин>.github.io/` — загрузка, тёмная тема без вспышки; (2) `_framework/blazor.webassembly*.js` и `blazor.boot.json` — 200, без 404 на подчёркивании; (3) deep link (например, `/settings` или любой клиентский роут) — HTTP 404, но рендерится приложение (ожидаемо, см. вопрос 4); (4) `manifest.webmanifest` — 200, `application/manifest+json`, DevTools → Application → Manifest без ошибок; (5) iOS Safari «На экран Домой» — standalone, иконка; (6) повторный push — новый деплой (environment github-pages, без protection rules деплоится с любой ветки; при желании — protection rule на default branch).

## Источники (сводно, все проверены 2026-12-14)

- github/docs (raw, ветка main): `content/pages/getting-started-with-github-pages/{configuring-a-publishing-source…,creating-a-github-pages-site,creating-a-custom-404-page…,securing-your-github-pages-site-with-https,troubleshooting-404-errors…}.md`
- github.com/actions/{deploy-pages,upload-pages-artifact,configure-pages,setup-dotnet,starter-workflows} — README + releases через api.github.com
- github.com/actions/runner-images — README + `images/ubuntu/Ubuntu2604-Readme.md`
- learn.microsoft.com (raw dotnet/AspNetCore.Docs): `aspnetcore/blazor/host-and-deploy/index.md`, `aspnetcore/blazor/host-and-deploy/webassembly/github-pages.md`
- github.com/dotnet/blazor-samples — `.github/workflows/static.yml` (официальный Blazor→Pages workflow)
- builds.dotnet.microsoft.com/dotnet/release-metadata (releases-index, 11.0/releases.json)
- api.nuget.org (регистрация `Microsoft.AspNetCore.Components.Gateway`)
- w3c.github.io/ServiceWorker (raw `index.bs`)
- jshttp/mime-db (`db.json`)
- Локально: SDK 11.0.101 (`Microsoft.NET.Sdk.StaticWebAssets.targets`, `…HtmlAssetPlaceholders.targets`, `Microsoft.NET.Sdk.BlazorWebAssembly.Current.props` / `.6_0.targets`), шаблон-пакет `microsoft.dotnet.web.projecttemplates.11.0.11.0.1.nupkg`, артефакты сборки GymTracker (`obj/.../staticwebassets.build.json`, `htmlassetplaceholders/{build,publish}/*.html`, `bin/Release/net11.0/GymTracker.staticwebassets.endpoints.json`)
- Живые HTTP-пробы: docs.github.com, mathiasbynens.be (кастомный 404 → статус 404)