# CLAUDE.md

## Проект

GymTracker — POC личного трекера силовых тренировок: Blazor WebAssembly (.NET 11), без сервера, данные — JSON-файлы в приватном GitHub-репозитории через REST API. Проект: `src/GymTracker`.
Когда работаешь над задачами проекта, читай карту решений `.scratch/gym-tracker-poc/map.md` (секции Notes и Decisions so far) и тикет задачи в `.scratch/gym-tracker-poc/issues/`.

## Запуск и проверка

- Сборка: `dotnet build src/GymTracker` (SDK 11.0.101).
- Запуск: `dotnet run` из `src/GymTracker` → http://localhost:5264; с телефона — по IP машины в той же LAN-сети.
- Хостинг: публичный GitHub Pages — push в `master` запускает `.github/workflows/pages.yml` (publish → artifact-деплой, без ручного push ветки gh-pages); URL — https://grafsnikers.github.io/BoringGymTrackerApp/ (подпуть; base href подставляется sed'ом в workflow). Push в remote делает только владелец руками (агенту пушить запрещено).
- Тестового репо/токена GitHub у агентов нет: проверяй сборкой и unit-тестами чистой логики без сети (сериализация, имена файлов `data/<date>-<slug>.json`, debounce/очередь автосохранения). gh CLI не установлен.

## Конвенции

- Mobile-first; тёмная тема — через CSS-переменные в `wwwroot/css/app.css`; навигация — нижний таб-бар (`Layout/NavMenu.razor`).
- Язык интерфейса — русский.
- Весь доступ к GitHub идёт через единый `GitHubClient` (тикет `issues/02-github-client.md`); страницы и компоненты вызывают только его.
- Навигационные URI — относительные, без ведущего слэша: `href="record"` (не `"/record"`) и `NavigationManager.NavigateTo("record")`; «на главную» — `href="."` (приложение живёт в подпути `/BoringGymTrackerApp/`, ведущий слэш резолвится в корень origin — [app-base-path.md](https://learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/app-base-path)).

## Жёсткие ограничения (решения владельца)

- Архитектура строго WASM: серверный код (SSR, контроллеры) в проект не вводится.
- Сохранение — API-коммит: Contents API PUT на каждый автосейв (каждый подход = один commit-объект в истории репо, message + content base64 + sha при обновлении). Прямой git push из браузера невозможен — github.com не отдаёт CORS-заголовки на git smart-HTTP endpoints (проверено live: `.scratch/gym-tracker-poc/research-github-as-db.md`).
- Git Data API — запасной путь для multi-file commit; инициализация пустого репо — первым Contents PUT (Git Data API на пустом репо даёт 409).
- Аутентификация: fine-grained PAT, вводится один раз на экране Настройки, хранится в localStorage, заголовок `Authorization: Bearer`; rate limit 5000 req/час.
