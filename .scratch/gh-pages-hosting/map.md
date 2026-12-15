# Map: GymTracker на gh-pages

Labels: wayfinder:map

## Destination

Путь до хостинга GymTracker на GitHub Pages полностью распутан: все решения по хостингу приняты (топология, URL с учётом подпути `/BoringGymTrackerApp/`, деплой, deep links, адаптация приложения под подпуть, состав репо), и сессия-исполнение может реализовать хостинг, ничего не решая заново. Финиш — **решения/спецификация**, не задеплоенное приложение: создание репо, правки кода под подпуть и запуск workflow — исполнение (итоговая спецификация + task-чеклист владельца).

## Notes

- Domain: личный трекер силовых тренировок (контекст — карта `.scratch/gym-tracker-poc/map.md`); приложение — Blazor WebAssembly (.NET 11), данные — JSON в **приватном** репо через Contents API (fine-grained PAT в localStorage).
- Трекер: local-markdown (`.scratch/gh-pages-hosting/`).
- Решения владельца (чартинг 2026-12-14, grilling-раунды 1–2):
  - **Топология**: код — публичный репо, весь solution как есть, **включая `.scratch/`** (владелец принял публичность внутренних заметок, раунд 2 Q1=б); данные — существующий приватный репо без изменений (owner/repo настраивается в приложении, привязки к коду нет). Имя репо уточнено 2026-12-15: **`grafsnikers/BoringGymTrackerApp`**, а не `<логин>.github.io` (тикет 03).
  - **URL**: ~~корень `https://<логин>.github.io/`, `<base href="/">` остаётся как есть, подпутей нет~~ — **утратило силу 2026-12-15** (решение владельца, тикет 03): сайт является project page `https://grafsnikers.github.io/BoringGymTrackerApp/`, то есть **подпуть**; `<base href>` и `start_url`/`scope` в `manifest.webmanifest` нужно приводить к `/BoringGymTrackerApp/`.
  - **Деплой**: GitHub Actions — push → `dotnet publish` → `actions/deploy-pages` (официальный artifact-путь), не ручной push ветки `gh-pages`.
  - **Deep links**: копия `index.html` → `404.html` в артефакте деплоя (решение принято, раунд 2 Q2=а; механику подтвердит тикет 01).
  - **Финиш карты** — решения, не исполнение (раунд 1 Q1=а).
- Ограничения среды: gh CLI не установлен, токена GitHub у агентов нет — создание репо и включение Pages = HITL-чеклист владельца (тикет 03); проверка деплоя — сборкой и HTTP-запросом к публичному URL (открывается без токена).
- **Поправка Facts (2026-12-15, проверено локально и анонимным GitHub API):** утверждение «у репозитория нет remote … push невозможен» было неверным. Remote `origin` → `https://github.com/grafsnikers/BoringGymTrackerApp.git` (публичный, `default_branch: master`); вся история (70 коммитов, tip `5f000dd`) запушена туда владельцем 2026-12-15 09:56. `has_pages` на момент проверки было `false`, после действий владельца — `true` (Source = GitHub Actions и Workflow permissions = Read and write — со слов владельца, анонимно не проверяются). Research-находки по-прежнему записываются файлами в каталоге трекера — ветка `research/<name>` не заводится, потому что пушить агенту нельзя (следующее ограничение), а не потому, что remote отсутствует.
- **Жёсткое ограничение (решение владельца, 2026-12-15): агенту пушить запрещено.** Все `git push`, `git remote add/set-url/rename` и прочие outward-операции выполняет только владелец руками. Обоснование — не техническая невозможность: на машине в Git Credential Manager лежат рабочие креденшелы `grafsnikers`, push пройдёт без запроса пароля. Ограничение действует на все сессии эффекта, включая сессию-исполнение.
- Skills: research (тикет 01), grilling/domain-modeling (тикет 02).

## Decisions so far

- [Grilling: спецификация workflow деплоя и верификация](issues/02-grilling-workflow-spec.md): 9 решений владельца (раунды 1–3) — base href через **sed в workflow** (исходник не трогаем, `--pathbase` отклонён — ломает dev-сервер), манифест **`"./"`**, навигационные URI **относительные** (правило в CLAUDE.md), deep links — **копия `index.html` → `404.html`** ратифицирована, триггер **без `paths`**, пиннинг **мажорные теги** (v5/v6/v7 — latest majors, API-проверка), `.nojekyll` **не добавляем**, состав репо **оставить как есть**, исполнение — агент коммитит/владелец пушит. Спецификация: [spec-deploy.md](spec-deploy.md) (7 правок исходников, готовый YAML workflow, чек-лист из 8 пунктов, 8 рисков первого прогона). Первичные доки закрыты прогоном `subpath-docs-retry` — секция в [subpath-facts.md](subpath-facts.md).

- [Research: механика деплоя .NET 11 Blazor WASM на GitHub Pages](issues/01-research-pages-dotnet11.md): .NET 11 на `ubuntu-latest` есть (предустановлен SDK 11.0.100; latest канала 11.0.101; `setup-dotnet@v6` + `11.0.x`/ga) — **fallback «publish локально» не нужен**; канонический паттерн — `upload-pages-artifact@v5` + `deploy-pages@v5`, `permissions: pages: write, id-token: write`, `environment: github-pages` (официальный пример для dotnet publish — static.yml в dotnet/blazor-samples); **`_nojekyll` не нужен** (artifact-деплой не гоняет Jekyll); `404.html` отдаётся со статусом 404 (эмпирически, доки не документируют), паттерн «копия `index.html` → `404.html`» для WASM-SPA работает; артефакт — `publish/wwwroot`, fingerprint резолвится в plain `blazor.webassembly.js`; `StaticWebAssetSpaFallbackEnabled` — серверный механизм, на Pages нулевой эффект; **PWA с корня работает без ограничений** (Chrome-install требует service worker — отдельная цель, не блокер). Готовый черновик workflow — в конце [research-pages-dotnet11.md](research-pages-dotnet11.md); ветка-триггер помечена `<DEFAULT_BRANCH>` — ждёт тикета 03.
- [Task: создать репо `<логин>.github.io` и включить Pages](issues/03-task-create-pages-repo.md): репо `grafsnikers.github.io` **не создаётся** — целевой публичный репо уже существует: **`grafsnikers/BoringGymTrackerApp`** (логин `grafsnikers`, user id `47172346`; создан владельцем 2026-12-15 09:56, в него уже запушена вся локальная история — 70 коммитов, tip `5f000dd`); Pages включён (`has_pages: true`), дефолтная ветка **`master`** → триггер workflow `branches: [master]`, заглушка `<DEFAULT_BRANCH>` в черновике заменена. **Финальный URL — подпуть `https://grafsnikers.github.io/BoringGymTrackerApp/`**, значит решение карты «корневой URL, `<base href>` не трогаем» отменено: `<base href>` и `start_url`/`scope` манифеста приводятся к `/BoringGymTrackerApp/`. **Агенту пушить запрещено** — решение владельца (креденшелы `grafsnikers` лежат в Git Credential Manager машины, поэтому запрет осознанный, а не технический). Побочно: секретов в истории нет (ротация не нужна), email автора публичен во всех 70 коммитах.

## Открытые тикеты

(нет — карта закрыта: все тикеты 01–03 resolved)

## Not yet specified

(пусто)

## Out of scope

- Свой домен / CNAME: выбран URL github.io с подпутём (решение владельца, раунд 2 Q3=а; уточнено тикетом 03).
- Чистка состава публичного репо (`.claude/`, `.agents/`): владелец 2026-12-15 решил оставить как есть (спецификация, решение 8). На хостинг не влияет; в порядке репозитория всплывёт, если владелец захочет — отдельный effort.
- Изменения data-репо и логики данных приложения (CRUD, синхронизация, CORS): хостинг их не касается — Contents API работает из любого origin (CORS api.github.com подтверждён live в POC-исследовании).
- Pages на приватном репо / платный план GitHub: отклонено топологией (раунд 1 Q2=а).
- Локальный запуск POC (`dotnet run` из `src/GymTracker`): продолжает работать как есть, миграция на хостинг не планируется.