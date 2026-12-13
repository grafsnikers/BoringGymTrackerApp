# GitHub как "БД" для Blazor WASM: запись через REST API из браузера (git push отклонён)

Дата исследования: 2026-12-13. Все выводы проверены по первым источникам (исходный код isomorphic-git, OpenAPI-спека GitHub API, живые CORS-запросы к api.github.com / github.com, документация docs.github.com).

## Вопрос

Можно ли из Blazor WebAssembly (.NET 8/9/10), без бэкенда, делать настоящий git commit + push в приватный GitHub-репозиторий, и как это лучше сделать для POC?

## Краткий ответ (рекомендация для POC)

**Настоящий git push (isomorphic-git / smart-HTTP) из браузера — нет, без своего CORS-прокси (github.com не отдаёт CORS на git-endpoints). Запись в приватный репо — да, через REST API с fine-grained PAT. Для POC: Contents API PUT на каждое автосохранение («API-коммит»: каждый PUT создаёт настоящий commit-объект в истории репо); Git Data API (createBlob + createTree + createCommit + updateRef) — запасной путь, если понадобится multi-file commit.**

> Обновление 2026-12-13 (решение владельца): основной механизм сохранения — Contents API PUT на каждое автосохранение (см. `issues/02-github-client.md` и Notes в `map.md`); Git Data API — только запасной путь. Итоговая рекомендация — в конце этого документа.

Причины, по которым git push отклонён, а REST API принят:

- `api.github.com` официально отдаёт `Access-Control-Allow-Origin: *` и разрешает заголовок `Authorization` — запросы из браузера работают из любого origin (проверено live, см. §4).
- И Contents API PUT, и Git Data API создают **настоящие** git commit-объекты (Git Data API — с parent, автором, деревом): запись через REST API даёт полноценную историю репо без git push.
- isomorphic-git технически умеет всё то же самое в браузере, но **push на github.com требует CORS-прокси**, т.к. github.com не отдаёт CORS-заголовки на git smart-HTTP endpoints (проверено live, см. §4). Для приватного repo прокси-вариант значит, что ваш PAT проходит через чужой сервер — неприемлемо.
- OAuth device flow из pure-WASM **не работает**: эндпоинт `github.com/login/device/code` не отдаёт `Access-Control-Allow-Origin` (проверено live) — браузер заблокирует чтение ответа.
- Риск PAT в localStorage (XSS-доступ к токену) — для личного POC приемлем при минимальных scope (один repo, только Contents: Read/Write), для «серьёзного» продукта — нет.

## Детали

### 1. isomorphic-git в Blazor WASM через JS interop

**Работоспособность.** isomorphic-git — pure-JS реализация git для Node и браузера без нативных зависимостей; умеет `commit` и `push` в git-remote «как GitHub». Актуальная версия на npm — 1.45.10, лицензия MIT. В браузере используется `src/http/web/index.js` поверх `fetch`; SHA-1 в браузерной сборке (`src/utils/createSha1.js`) — чистый JS, **WebCrypto для хеширования не требуется** (ограничение по crypto не критично).

**fs.** Брейзеру нужен fs-адаптер: официально рекомендует **LightningFS** (IndexedDB-backed, «designed from scratch for isomorphic-git») или ZenFS. Репозиторий нужно хранить в IndexedDB и синхронизировать с remote через fetch/push — это заметно тяжелее, чем «PUT файла».

**Готовые обёртки.** На NuGet готовых wrappers для isomorphic-git **нет** (поиск по NuGet API — ни одного релевантного пакета; поиск GitHub repo по `isomorphic-git blazor`, `isogit`, `blazor git interop` — 0 результатов). Стандартный путь в Blazor WASM — свой JS-модуль (npm-пакет + бандлер, либо `<script>` с unpkg), вызываемый через `IJSRuntime.InvokeAsync`. Это самописная прослойка, не проверенная временем.

**Главное ограничение — CORS.** Чтобы push/fetch с https-remote сработал из браузера, isomorphic-git использует CORS-прокси (параметр `corsProxy`, публичный `https://cors.isomorphic-git.org` на базе `@isomorphic-git/cors-proxy`), потому что «none of the major git hosting sites use CORS headers that would allow browsers to clone» (официальный блог isomorphic-git). GitHub не отдаёт CORS на git-endpoints (см. §4), поэтому для **приватного** репозитория единственный корректный вариант — self-hosted прокси (`@isomorphic-git/cors-proxy` — простой Node-сервис), через который будет ходить PAT в Basic-auth заголовке. Это допустимо, если прокси свой, но это лишняя инфраструктура для POC.

**Вывод:** технически возможно (isomorphic-git + LightningFS + JS interop + self-hosted CORS proxy + PAT через `username`/`onAuth`), но это самый сложный путь: JS-interop слой, fs-эмуляция, прокси, размер бандла. Готовых Blazor-обёрток нет.

### 2. GitHub API: полноценный commit через Git Data API (и Contents API)

**Contents API PUT (`PUT /repos/{owner}/{repo}/contents/{path}`) — это тоже настоящий commit.** По OpenAPI-спеке (`repos/create-or-update-file-contents`) принимает `message` (required), `content` (required, utf-8/base64), `sha`, `branch`, `committer`, `author`. GitHub создаёт реальный commit-объект в истории. Ограничения: **один файл за вызов**, для обновления существующего файла обязателен текущий `sha`blob'а (иначе конфликт), нельзя удалить несколько файлов/директорий одним вызовом.

**Git Data API — полноценный git commit «вручную».** Официальный гайд «Using the REST API to interact with your Git database» (docs.github.com) прямо говорит: «this basically allows you to reimplement a lot of Git functionality with the REST API». Последовательность на каждый коммит (из официального гайда):

1. `GET` текущего commit (или `GET /git/ref/heads/{branch}`) → parent SHA;
2. `POST /repos/{owner}/{repo}/git/blobs` (`create-blob`: `content`, `encoding` utf-8/base64) → blob SHA;
3. `POST /repos/{owner}/{repo}/git/trees` (`create-tree`: массив `{path, mode, type, sha}`; mode `100644` и т.д.) → tree SHA. Можно указать `tree` = SHA существующего tree, чтобы патчить только изменённые файлы;
4. `POST /repos/{owner}/{repo}/git/commits` (`create-commit`: `message`, `tree`, `parents[]`, `author`) → commit SHA;
5. `PATCH /repos/{owner}/{repo}/git/refs/heads/{branch}` (`update-ref`: `sha`, `force` — по умолчанию `false`, т.е. только fast-forward) → «push».

Нюансы (из спеки и гайда):

- **Конкурентность/SHA**: `update-ref` без `force` отклонит non-fast-forward (защита от перезаписи чужой работы). Если между чтением HEAD и `update-ref` кто-то успел запушить — получите ошибку; нужно перечитать ref и повторить (сборка дерева от актуального base).
- **Пустой repo**: Git Data API вернёт `409 Conflict` для пустого/недоступного репозитория; инициализировать можно через Contents PUT (официальный гайд).
- **Rate limits**: 5 000 запросов/час на PAT/пользователя (документация GitHub, `data/reusables/rest-api/primary-rate-limit-authenticated-users.md`). Один коммит через Git Data API = ~4–5 вызовов (blob'ы по одному на файл!) — для «БД» из нескольких JSON-файлов это нормально для POC, но кэш/батчинг продумать стоит. Есть также secondary rate limits.
- **Лимит blob'а**: файлы до 100 MB; base64-контент передаётся в JSON-теле.

### 3. Аутентификация из браузера без сервера

- **Fine-grained PAT в localStorage** — реально для POC. Токен создаётся с минимальными правами (один репозиторий; permission «Contents: Read and write»; для Git Data API нужны contents/Git database права — см. «Permissions required for fine-grained personal access tokens»). Отправляется как `Authorization: Bearer <token>` (или `token <pat>`). CORS это разрешает (см. §4). **Риск:** любой XSS в приложении крадёт токен; localStorage виден в devtools; токен лежит в браузере каждого пользователя. Для личного POC — ок, для мультипользовательского продукта — нет. Альтернатива без сервера: пользователь сам вставляет PAT в UI на каждой сессии (хранить в памяти) — чуть чище.
- **OAuth device flow из pure-WASM — не работает.** Live-проверка: `POST https://github.com/login/device/code` с `Origin` возвращает 200 (при корректном `Content-Type: application/x-www-form-urlencoded` и `client_id`) **но без заголовка `Access-Control-Allow-Origin`** — браузерный `fetch` не сможет прочитать ответ, CORS его заблокирует. Плюс сам device flow по документации — «for a headless application, such as a CLI tool». Значит, для WASM-приложения device flow требует либо бэкенд-прослойки, либо ручной передачи токена.
- **OAuth web flow (redirect)** теоретически возможен для SPA (authorization code + PKCE), но требует зарегистрированного OAuth App и хэндлинга callback — тоже лишняя движуха для POC.

### 4. CORS: что разрешает GitHub

Проверено live-запросами (декабрь 2026):

- **`api.github.com` — полноценный CORS.** Preflight `OPTIONS` возвращает `Access-Control-Allow-Origin: *`, `Access-Control-Allow-Methods: GET, POST, PATCH, PUT, DELETE`, `Access-Control-Allow-Headers: Authorization, Content-Type, ...` (список включает `Authorization`, `Content-Type`, `If-Match`, `X-GitHub-Api-Version` и др.), а также раскрытие rate-limit заголовков. Обычный `GET` тоже отдаёт `Access-Control-Allow-Origin: *`. **Вывод: любой origin браузера может ходить в REST API с `Authorization` заголовком.**
- **`github.com` git smart-HTTP endpoints — CORS НЕТ.** `GET https://github.com/{owner}/{repo}.git/info/refs?service=git-upload-pack` с `Origin` возвращает 200 **без** `Access-Control-Allow-Origin`; `POST .../git-receive-pack` — 401, тоже без CORS-заголовков. Это и есть причина существования CORS-прокси в isomorphic-git (подтверждается официальным блогом проекта: «none of the major git hosting sites use CORS headers»).
- **Device flow endpoint** (`github.com/login/device/code`) — CORS-заголовков нет (см. §3).

Итого: REST API (api.github.com) — из браузера можно; «настоящий git push» по HTTP на github.com — только через прокси.

## Рекомендация для GymTracker POC (актуализирована 2026-12-13)

1. Хранилище: один JSON-файл на тренировку (`data/<date>-<slug>.json`) в приватном репо.
2. При каждом автосохранении (каждый подход): `PUT /repos/{owner}/{repo}/contents/data/<date>-<slug>.json` — `message` + `content` (base64) + `branch`, при обновлении существующего файла — текущий `sha` (предварительный GET). Пустой репо инициализируется первым Contents PUT. При 409/устаревшем sha — перечитать файл и повторить PUT (однопользовательский сценарий). Запасной путь при multi-file commit: Git Data API (`GET /git/ref/heads/{branch}` → `createBlob` → `createTree` → `createCommit` с parent = base commit → `PATCH git/ref/heads/{branch}`; на пустом репо даёт 409).
3. Аутентификация: fine-grained PAT (scope: только этот repo, Contents R/W), пользователь вводит его в UI; для POC допустимо сохранить в `localStorage`.
4. Если когда-нибудь понадобится «настоящий» git с историей/ветками локально — вернуться к isomorphic-git + self-hosted `@isomorphic-git/cors-proxy`, но это уже не POC-уровень сложности.

## Источники

- isomorphic-git README (pure JS, fetch/push без native deps, MIT): https://github.com/isomorphic-git/isomorphic-git
- isomorphic-git docs/authentication.md (push с username+token, onAuth, PAT при 2FA): https://github.com/isomorphic-git/isomorphic-git/blob/main/docs/authentication.md
- isomorphic-git docs/fs.md (LightningFS/ZenFS для браузера): https://github.com/isomorphic-git/isomorphic-git/blob/main/docs/fs.md
- isomorphic-git browser SHA-1 (чистый JS, без WebCrypto): https://github.com/isomorphic-git/isomorphic-git/blob/main/src/utils/createSha1.js
- isomorphic-git web http backend (fetch): https://github.com/isomorphic-git/isomorphic-git/blob/main/src/http/web/index.js
- Блог isomorphic-git про CORS-прокси и «git hosting sites don't use CORS headers»: https://isomorphic-git.org/blog/2018/07/23/isomorphic-git-dot-org-corporate-sponsors-and-a-new-CORS-proxy.html и https://isomorphic-git.org/blog/2018/07/05/cors-proxy-disabled.html
- GitHub OpenAPI spec (create-blob/create-tree/create-commit/update-ref/create-ref параметры, force default=false): https://github.com/github/rest-api-description (descriptions/api.github.com/dereferenced/api.github.com.deref.json)
- GitHub docs: Using the REST API to interact with your Git database (workflow, 409 на пустой repo): https://docs.github.com/rest/guides/using-the-rest-api-to-interact-with-your-git-database
- GitHub docs: Git database endpoints (blobs/trees/commits/refs): https://docs.github.com/rest/git
- GitHub docs: Rate limits (5000 req/hr на PAT): https://docs.github.com/rest/using-the-rest-api/rate-limits-for-the-rest-api
- GitHub docs: Fine-grained PAT permissions: https://docs.github.com/rest/authentication/permissions-required-for-fine-grained-personal-access-tokens
- GitHub docs: Authorizing OAuth apps / device flow (headless apps): https://docs.github.com/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps
- Live CORS-проверки (2026-12-13): `OPTIONS/GET api.github.com` (ACAO: *, методы и заголовки разрешены); `GET github.com/*.git/info/refs`, `POST github.com/login/device/code` (CORS-заголовков нет).
- NuGet search (готовых wrappers isomorphic-git для .NET нет): https://azuresearch-usnc.nuget.org/query?q=isomorphic+git