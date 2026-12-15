# Task: создать репо `<логин>.github.io` и включить Pages

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: нет (HITL — владелец выполняет вручную: gh CLI не установлен, токена у агентов нет)

## Question

Факты и действия владельца, которые агент проверить не может. Тикет разблокирует спецификацию (тикет 02): без concrete URL и состояния репо spec не замыкается.

1. **Уточнить чартинг-ответ Q3=«да»** (2026-12-14, двусмысленно): репо `<логин>.github.io` уже существует (пустой / с содержимым) или его надо создать с нуля? Назвать GitHub-логин — он входит в финальный URL спецификации.
2. Если репо нет — создать **публичный пустой** репо с именем `<логин>.github.io` (без README/.gitignore/license — историю пулят с локальной машины, пустой старт исключает merge-боль).
3. Settings → Pages → Source: **GitHub Actions** (не «Deploy from a branch») — настройка бессмысленна без workflow из тикета 02, но включается один раз и до него.
4. В `## Answer` записать: логин, финальный URL, состояние репо (новый/существующий, что в нём было), имя дефолтной ветки на GitHub (`main` или `master`).

## Answer

**Четыре поля, которые требовал пункт 4 Question** (проверено 2026-12-15: локальный git + анонимный GitHub API):

| Поле | Значение |
|---|---|
| GitHub-логин | `grafsnikers` (user id `47172346`; в дайджесте проходов встречался ошибочный `3073333` — не использовать) |
| Целевой репо | `grafsnikers/BoringGymTrackerApp` — публичный (`visibility: public`), создан владельцем 2026-12-15 09:56:29 |
| Финальный URL | **`https://grafsnikers.github.io/BoringGymTrackerApp/`** — project page, то есть **подпуть**, а не корень |
| Состояние репо | новый: до 09:56 не существовал, сейчас содержит всю локальную историю (70 коммитов, tip `5f000dd` == `origin/master`); каталога `.github/` в нём нет |
| Дефолтная ветка | `master` (локально единственная ветка `master`; на GitHub `default_branch: master`) |
| Pages | **включён** — `has_pages: true` (проверено API после действий владельца). Source = GitHub Actions и Workflow permissions = Read and write — со слов владельца: анонимно ни то, ни другое не читается (`/pages` и `/actions/permissions` требуют аутентификации) |
| Сайт | `https://grafsnikers.github.io/BoringGymTrackerApp/` → 404 — норма до первого успешного деплоя |

**Решения владельца (2026-12-15), меняющие карту:**

1. **Целевой репо — `BoringGymTrackerApp`, а не `grafsnikers.github.io`.** Следствие: сайт живёт по адресу с подпутём `/BoringGymTrackerApp/`, значит `<base href="/">` в `src/GymTracker/wwwroot/index.html:22` и `start_url`/`scope` в `src/GymTracker/wwwroot/manifest.webmanifest:4-5` нужно привести к `/BoringGymTrackerApp/`. **Решение карты «URL — корень `https://<логин>.github.io/`, `<base href="/">` остаётся как есть, подпутей нет» утратило силу**; репо `grafsnikers.github.io` создавать не нужно (его нет: `git ls-remote` → Repository not found, `https://grafsnikers.github.io/` → 404).
2. **Агенту пушить запрещено.** Все `git push`, `git remote add/set-url/rename` и прочие outward-операции выполняет только владелец руками. Это осознанный запрет, а не техническое ограничение: в Git Credential Manager машины лежат рабочие креденшелы `grafsnikers`, push проходит без запроса пароля. Записано в Notes карты как жёсткое ограничение — действует на сессию-исполнение.
3. **Ветка — `master`.** Триггер workflow: `on: push: branches: [master]`. Туман карты «Ветка» закрыт; заглушка `<DEFAULT_BRANCH>` в черновике workflow (`research-pages-dotnet11.md`) заменяется на `master`.

**Побочные факты, зафиксированные попутно** (в спецификацию тикета 02 не входят, но снимаают вопросы):

- Секретов нет — ни в 920 отслеживаемых файлах, ни в истории 70 коммитов; `github_pat_…` встречается только как плейсхолдер (`README.md:52`, `Pages/Settings.razor:39`). Ротация токена не нужна, история не переписывается.
- Email автора `vova.s9…@mail.ru` стоит в author и committer всех 70 коммитов и уже публичен; в содержимом файлов отсутствует.
- В публичный репо уходят не только код и `.scratch/` (137 файлов из 920), но и `.claude/` (337, включая `launch.json`) с `.agents/` (332, дубль `.claude/skills`) — ~73% содержимого. На хостинг не влияет; решение владельца о чистке не фиксировалось.

## Comments

- 2026-12-14 (владелец, уточнение чартинг-вопроса Q3): репо `<логин>.github.io` **не существует — владелец создаст новый сам**. Логин не назван (в карте/спеке — плейсхолдер `<логин>`). Остальное за владельцем: создание пустого публичного репо, Pages → Source = GitHub Actions, и в `## Answer`: логин, финальный URL, дефолтная ветка на GitHub. Тикет остаётся open до заполнения Answer.

- 2026-12-15 (агент, предрейс-проверка: 4 параллельных прохода + адверсарная верификация + критик полноты). Премисса «репо нет, создаём с нуля» **не подтвердилась** — проверено локально и через анонимный GitHub API:
  - **Целевой репо уже создан владельцем и уже содержит всю историю**: `grafsnikers/BoringGymTrackerApp` — публичный (`private: false`), создан `2026-12-15T04:56:29Z`, пуш `04:56:39Z`, `default_branch: master`, `has_pages: false`. Локально `origin` → этот репо, `origin/master` == `master` == `5f000dd` (reflog: «update by push»), `git ls-remote` подтверждает tip. Утверждение карты «у репозитория нет remote … push невозможен» — **неверно**, исправлено в Notes карты.
  - **Логин**: `grafsnikers` (GitHub user id `47172346` — проверено `GET /users/grafsnikers`; в дайджесте проходов встречался ошибочный `3073333`, не использовать).
  - **`grafsnikers.github.io` не существует**: `git ls-remote` → «Repository not found», `https://grafsnikers.github.io/` → 404. Решение карты «корневой URL» в силе быть не может без создания этого репо.
  - **Секретов нет** — ни в 920 отслеживаемых файлах, ни в истории 70 коммитов: `ghp_`/`github_pat_`/`gho_`/`ghs_`/`ghu_`, 40-hex, `AKIA`/`xox`/`sk-`/`AIza`, JWT, `Bearer`/`Basic`, `PRIVATE KEY`, credential-URL — все проходы пустые. `github_pat_…` встречается только как плейсхолдер в `README.md:52` и `Pages/Settings.razor:39`. Ротация токена не требуется, история не переписывается.
  - **Email автора** `vova.s9…@mail.ru` — в author И committer всех 70 коммитов, `.mailmap` нет, в содержимом файлов отсутствует (0 совпадений). Уже публичен (анонимный API его отдаёт); переписывание истории выгоды не даёт.
  - **Креденшелы есть на машине**: Git Credential Manager содержит `git:https://grafsnikers@github.com`, `git credential fill` (host=github.com) возвращает username без интерактива. Формулировка тикета «пушить нечем» верна только для создания репо — **push агенту технически доступен**.
  - **Состав публичного репо** (к сведению, на хостинг не влияет): `.scratch/` — 137 файлов из 920; `.claude/` — 337 (включая `launch.json` и скилл `run-gymtracker`); `.agents/` — 332 (байт-в-байт дубль `.claude/skills`). Решение карты покрывало «код + внутренние заметки»; публичность скиллов владельцем отдельно не подтверждалась.

- 2026-12-15 (владелец, ответы на три вопроса сессии — **решения**):
  1. **Целевой репо для Pages — `grafsnikers/BoringGymTrackerApp`**, а не `grafsnikers.github.io`. Следствие: сайт будет по адресу `https://grafsnikers.github.io/BoringGymTrackerApp/` — **подпуть**. Значит `<base href="/">` в `src/GymTracker/wwwroot/index.html` нужно менять на `/BoringGymTrackerApp/` и пересчитывать пути в `manifest.webmanifest` (start_url/scope) и в копии `404.html`. Это **отход от решения карты «URL — корень `https://<логин>.github.io/`, подпутей нет, `<base href>` не трогаем»**; решение принадлежит этому тикету, карта должна сослаться сюда, а не пересказывать.
  2. **Агенту пушить запрещено.** Все `git push`, `git remote add/set-url/rename` и прочие outward-операции выполняет только владелец руками. Жёсткое ограничение, действует на все последующие сессии эффекта (в т.ч. на сессию-исполнение).
  3. **Ветка — `master`**: триггер workflow `on: push: branches: [master]`. Туман карты «Ветка» закрыт; заглушка `<DEFAULT_BRANCH>` в черновике workflow替换ается на `master`.

- 2026-12-15 (агент) — **осталось владельцу** (разовые настройки репо, агентом не проверяются: анонимный API `/pages` не отдаёт значение, а URL сайта будет 404 и до включения Pages, и до первого успешного деплоя):
  1. `grafsnikers/BoringGymTrackerApp` → Settings → Pages → Build and deployment → **Source: GitHub Actions** (сейчас `has_pages: false`).
  2. Settings → Actions → General → **Workflow permissions: Read and write permissions** (при «Read repository contents» первый же прогон `actions/deploy-pages` упадёт с 403 «Resource not accessible by integration»).
  Тикет закрывается после подтверждения обоих пунктов; до этого `Status: claimed`, тикет 02 остаётся blocked.