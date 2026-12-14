---
name: run-gymtracker
description: Build, run, and drive GymTracker (Blazor WASM). Use when asked to start GymTracker, run its tests, build it, take a screenshot of its UI, switch its theme, or interact with the running app.
---

GymTracker — мобильный трекер силовых тренировок (Blazor WebAssembly, .NET 11), данные — JSON в приватном GitHub-репо. Это веб-приложение: агент управляет им так — `dotnet run` поднимает сервер на http://localhost:5264, поверх гоняется `.claude/skills/run-gymtracker/driver.mjs` (headless Edge через Playwright: nav/expect/click/fill/theme/shot/errors). Все пути ниже — от корня репозитория.

## Prerequisites

Проверено на Windows (Git Bash):

- .NET SDK 11.0.101 (`dotnet --version`).
- Node.js (проверено на v26) + установленный Microsoft Edge — драйвер использует `channel: 'msedge'`, Chromium не скачивается.
- Один раз: `cd .claude/skills/run-gymtracker && PLAYWRIGHT_SKIP_BROWSER_DOWNLOAD=1 npm install` (ставит только playwright + playwright-core).

## Build

```bash
dotnet build GymTracker.slnx        # приложение + тесты, 0 предупреждений
```

## Run (agent path)

1. Сервер в фоне (из корня репозитория) и ожидание готовности по порту:

```bash
dotnet run --project src/GymTracker &
timeout 60 bash -c 'until curl -sf http://localhost:5264 >/dev/null; do sleep 1; done'
```

2. Драйвер. В Git Bash аргументы-пути ОБЯЗАТЕЛЬНО с `MSYS_NO_PATHCONV=1` (иначе `/record` превращается в `C:/Program Files/Git/record` — см. Gotchas). Representative-флоу (тёмная тема → переключение на светлую → скриншоты → ошибки консоли), проверен целиком:

```bash
MSYS_NO_PATHCONV=1 node .claude/skills/run-gymtracker/driver.mjs \
  nav /record expect "Запись тренировки" shot record-dark \
  nav /settings expect "GitHub-токен" click "Светлая" theme shot settings-light \
  nav /history expect "Открыть" theme shot history-light \
  errors
```

Ожидаемый вывод: `theme: data-theme=light localStorage=light` после клика «Светлая»; `errors` ожидается полностью пустым (`console errors: нет`, exit 0) — с 2026-12-14 404 на `GymTracker.styles.css` устранён (see Gotchas); любой HTTP-код/ошибка — уже проблема. Exit code драйвера = 1, если были ошибки консоли.

| команда | что делает |
|---|---|
| `nav <путь\|url>` | переход (путь от BASE, по умолчанию `http://localhost:5264`, override — `GYMTRACKER_URL`) |
| `expect <текст>` | ждать видимого текста (30 с) — единственный надёжный способ дождаться Blazor |
| `click <текст>` | тап по кнопке/ссылке с таким именем (substring, без учёта регистра) |
| `fill <селектор> <текст>` | заполнить поле |
| `theme` | напечатать `data-theme` <html> и `gymtracker.theme` из localStorage |
| `shot <имя>` | полностраничный скриншот |
| `errors` | ошибки консоли + HTTP >= 400 (с URL) |

Скриншоты → `%TEMP%/gymtracker-shots/` (override — `GYMTRACKER_SHOTS`). Серые маркеры страниц для `expect` (не путать с таб-баром): /record — «Запись тренировки», /settings — «GitHub-токен», /history — «История» h1 не уникален, берите контент (например «Открыть» или «Загружаю тренировки»).

3. Остановить сервер — убить слушателя порта (в Git Bash слэши удваиваются):

```bash
pid=$(netstat -ano | grep ":5264 " | grep LISTENING | awk '{print $5}' | head -1)
taskkill //PID $pid //T //F
```

## Run (human path)

```bash
dotnet run --project src/GymTracker   # -> http://localhost:5264; с телефона — IP машины в LAN. Остановка: Ctrl-C.
```

## Test

```bash
dotnet test src/GymTracker.Tests      # все тесты зелёные, ~1 с; сеть не нужна
```

## Gotchas

- **Git Bash ломает аргументы-пути**: `node driver.mjs nav /record` → URL `http://localhost:5264/C:/Program Files/Git/record` (MSYS path conversion). Сервер на такой путь отдаёт index.html → Blazor показывает «Not Found», а `expect "Запись"` ВСЁ РАВНО проходит (это подпись в таб-баре!). Фикс: `MSYS_NO_PATHCONV=1` перед командой или полный URL.
- **`expect` по тексту таб-бара — ложный успех**: «Запись», «История», «Упражнения», «Настройки» есть на КАЖДОЙ странице. Для проверки что именно та страница загрузилась — уникальный текст из h1/контента («Запись тренировки», «GitHub-токен»).
- **Каждый запуск драйвера — свежий профиль браузера**: localStorage пуст → тема всегда тёмная по умолчанию. Чтобы проверить светлую, кликайте «Светлая» в ТОЙ ЖЕ сессии драйвера (несколько команд в одном вызове), потом сверяйтесь через `theme`.
- **404 на `GymTracker.styles.css` — устранён 2026-12-14**: index.html ссылался на scoped-CSS бандл, а scoped-CSS в проекте нет (`<style>`-блоков в .razor нет), бандл не генерится — ссылка давала 404 при каждой загрузке. Ссылка удалена из index.html (с комментарием); если scoped-CSS в .razor появится, `<link href="GymTracker.styles.css" rel="stylesheet" />` нужно вернуть. `errors` теперь ожидается полностью пустым.
- **Первая загрузка Blazor WASM медленная** (до десятков секунд): только `expect`, никаких `sleep`.
- **`taskkill` в Git Bash**: флаги удваивать — `//PID //T //F`, иначе MSYS склеит их в пути.
- **Доступ с телефона только по HTTPS** (`https://<IP>:5265`, сервер биндит http 5264 + https 5265): по `http://<IP>:5264` страница вечно висит на загрузке — Blazor-рантайм требует `crypto.subtle`, а он доступен только в secure context (localhost или HTTPS). Симптом в консоли: `This engine doesn't support crypto.subtle`. Для e2e по самоподписанному HTTPS-эндпоинту контексту Playwright нужен `ignoreHTTPSErrors: true`.
- **Кнопка «Проверить и сохранить» в Настройках требует валидный PAT и сеть** — в e2e без токена не жать; для UI-проверок хватает навигации и переключателя темы.

## Troubleshooting

- **Порт 5264 занят / `address already in use`**: предыдущий `dotnet run` не остановлен — убить слушателя порта командой из «Run (agent path), шаг 3».
- **`Executable doesn't exist at ...msedge...`**: на машине нет Edge по ожидаемому пути — проверить `where msedge` / установить Edge, либо сменить `channel` в `driver.mjs`.
- **`Cannot find module 'playwright'`**: не сделан одноразовый `npm install` в `.claude/skills/run-gymtracker/`.
- **Драйвер висит на `click`**: элемент с таким текстом не найден за 10 с — сначала `expect` нужного маркера страницы, потом клик (см. Gotchas про таб-бар).
- **Страница не грузится сразу после сборки (404/500 на статике)**: `dotnet run` (в т.ч. `--no-build`) сразу после `dotnet build` может поднять dev-сервер с устаревшим состоянием статик-ассетов — `/` и `/_framework/*.js` отдают 404, bootstrap css с `Accept-Encoding: gzip` — 500 (`ArgumentOutOfRangeException (Parameter 'count')`). Симптом: `page.goto` падает с `ERR_HTTP_RESPONSE_CODE_FAILURE`, а curl без gzip-заголовка отдаёт 200. Это проблема среды/SDK, не баг приложения: перезапустить сервер (убить слушателя порта, запустить заново) — после перезапуска всё отдаётся 200.