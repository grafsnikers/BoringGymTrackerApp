# GitHubClient: чтение и запись тренировок через API

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: 01
AFK: да

## Question

Реализовать клиент GitHub API поверх решений из research-github-as-db.md.

**Принятый механизм сохранения — «API-коммит» через Contents API PUT, а не git push.** Прямой git push из браузера в приватный репо невозможен без своего CORS-прокси: github.com не отдаёт CORS-заголовки на git smart-HTTP endpoints (проверено live, см. research-github-as-db.md). Решение владельца 2026-12-13. Каждый PUT файла создаёт настоящий commit-объект в истории репо.

Реализовать в клиенте:
- fine-grained PAT: ввод на экране настроек, хранение в localStorage, заголовок `Authorization: Bearer`;
- чтение: список файлов каталога `data/` + GET содержимого тренировки (Contents API, base64 → JSON);
- формат хранилища: один JSON-файл на тренировку, `data/<date>-<slug>.json` (дата тренировки в ISO `yyyy-MM-dd` + slug из имени первой записи). Точный slug-детерминизм (реализация `Services/WorkoutFileName.cs`):
  - только строчные латинские `a-z`, цифры `0-9` и дефисы;
  - пробелы и `_` → дефис;leading/trailing дефисы и множественные дефисы схлопываются (не более одного подряд);
  - прочие символы (кириллица, пунктуация, скобки, Unicode-пробелы) отбрасываются; транслит не делается;
  - если после очистки slug пуст (нет латинских/цифровых символов) — fallback `workout`, т.е. файл `data/<date>-workout.json`;
  - пример: `"  Bench   Press  "` → `bench-press`, `"Squat (60kg)"` → `squat-60kg`, `"Жим лёжа"` → `workout`.
- запись: `PUT /repos/{owner}/{repo}/contents/data/<date>-<slug>.json` (message + content base64 + branch; `sha` при обновлении существующего файла) — каждый подход автосохраняется этим запросом;
- конфликт sha: при 409/устаревшем sha — перечитать файл (GET), повторить PUT с новым base (однопользовательский сценарий, 1–2 повтора достаточно);
- инициализация пустого приватного репо: первый Contents PUT (Git Data API на пустом repo даёт 409);
- базовые ошибки — понятное сообщение в UI: нет токена; 401 (невалидный/отозванный PAT); 403/404 с rate-limit сообщением (лимит 5000 req/час — показать остаток/сброс при наличии заголовков); сеть/offline;
- конфиг приложения: URL (owner/repo) приватного репозитория и branch (по умолчанию `main`).

Запасной путь (вне POC, при необходимости multi-file commit): Git Data API (createBlob → createTree → createCommit → updateRef).

## Answer

Резолв 2026-12-13. Реализовано и проверено.

### Что сделано

**Продакшен-код (`src/GymTracker/`):**
- `Models/Workout.cs` — модель POC: `Workout { Date, Exercises }`, `Exercise { Name, Sets }`, `WorkoutSet { Weight, Reps }`.
- `Services/TokenStore.cs` — `GitHubCredentials` + `TokenStore`: fine-grained PAT и настройки репо (token/owner/repo/branch, ключи `gymtracker.*`) в localStorage через JSInterop; ветка по умолчанию `main`.
- `Services/GitHubClient.cs` — единый клиент GitHub API поверх внедрённого `HttpClient` (BaseAddress `https://api.github.com/`, заголовок `Authorization: Bearer`):
  - чтение: `ListWorkoutsAsync` (каталог `data/` → GET каждого `*.json` → base64 → JSON, сортировка от новых к старым; отсутствующий каталог в свежем репо — не ошибка), `GetWorkoutAsync`; в памяти — кэш списка с TTL 10 с, инвалидация после записи;
  - запись: `SaveWorkoutAsync` — `PUT /repos/{owner}/{repo}/contents/data/<date>-<slug>.json` (message + content base64 + branch; `sha` из предварительного GET при обновлении); при 409 — один повтор (GET нового sha + PUT); первый PUT создаёт файл и каталог (инициализация пустого репо);
  - `ValidateTokenAsync` — GET /user (проверка токена на экране Настроек);
  - ошибки: `GithubNotConfiguredException` (нет токена/репо, невалидные owner/repo), `GithubAuthException` (401), `GithubRateLimitException` (403/404 + `X-RateLimit-*`: остаток и время сброса), `GithubNetworkException` (offline), `GithubNotFoundException`, `GithubConflictException` (`Services/GithubExceptions.cs`);
- `Services/WorkoutFileName.cs` — детерминированный slug для `data/<date>-<slug>.json` (детерминизм зафиксирован в Question выше, fallback `workout`).
- `Services/WorkoutJson.cs` — сериализация: camelCase, ISO-дата, кириллица без `\uXXXX`-экранирования, round-trip детерминирован.
- `Services/AppSettings.cs` + `wwwroot/appsettings.json` — конфиг по умолчанию (owner/repo/branch); актуальные значения хранятся в Настройках.
- `Pages/Settings.razor` — форма: owner, repo, branch, PAT (ввод + проверка через GET /user + сохранение в localStorage); `_Imports.razor`, `Program.cs` — DI-регистрация `TokenStore` и `GitHubClient`.

### Тесты (`src/GymTracker.Tests/`, xUnit, net11.0)

- `Fakes.cs` — фейковый `HttpMessageHandler` + фейковый `IJSRuntime` (вся проверка — без сети);
- `GitHubClientTests.cs` — URL/заголовки/Basic-auth-полезная нагрузка PUT, base64 round-trip, sha-ретрай при 409, создание файла без sha, каталог 404 → пустой список, кэш, 401/403 rate-limit/сеть → типизированные ошибки;
- `WorkoutFileNameTests.cs` — slug-детерминизм (примеры из Question, fallback);
- `WorkoutSerializationTests.cs` — round-trip и формат JSON.
- Итого: **41 тест, все проходят** (`dotnet test`: 41 пройдено / 0 пропущено).

### Как проверялось

`dotnet build` + `dotnet test` (SDK 11.0.101) — зелёные. Интеграционные тесты против реального GitHub API не гонялись: тестового репо/токена нет; контракт Contents API зафиксирован фейками по документации GitHub.

### Осталось на потом

- Страница записи тренировки с автосохранением каждого подхода — тикет 03 (`issues/03-workout-record.md`); история по упражнению — тикет 04.
- Кэш чтения с TTL уже сделан (10 с в памяти); при росте числа тренировок — оптимизация (пагинация/частичное чтение) не для POC.
- Оптимистичный UI автосохранения (статус «сохранено/ошибка» на странице записи) — тикет 03.
- Live-проверка против тестового приватного репо (первый PUT, sha-ретрай) — вручную при первом запуске с реальным токеном.