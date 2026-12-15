# Спецификация деплоя GymTracker на GitHub Pages

Тикет: `issues/02-grilling-workflow-spec.md` (grilling, раунды 1–3, владелец 2026-12-15). Источники фактов: `research-pages-dotnet11.md` (тикет 01), `subpath-facts.md` (аудит + секция «Первичные доки»), тикет 03. Сессия-исполнение реализует хостинг по этому документу, не решая ничего заново.

## Решения владельца (финальные)

| # | Решение | Выбор |
|---|---|---|
| 1 | Где живёт base href | **sed-шаг в workflow** между publish и копированием `404.html`; исходник остаётся `<base href="/" />` |
| 2 | `start_url`/`scope` в манифесте | **`"./"`** |
| 3 | Форма навигационных URI | **относительные** (`record`, `.`), без ведущего слэша |
| 4 | Deep links | **копия `index.html` → `404.html`** (ратифицирована в условиях подпути) |
| 5 | Триггер | **без `paths`-фильтра** |
| 6 | Пиннинг actions | **мажорные теги** (`@v5`, `@v6`, `@v7`) |
| 7 | `.nojekyll` | **не добавляем** + чек-лист `_framework/*.js → 200` |
| 8 | Состав публичного репо | **оставить как есть** (`.claude/`, `.agents/` не чистим) |
| 9 | Модель исполнения | агент коммитит локально, **пушит только владелец руками** |

Факты, на которые опирается спецификация (подробности и цитаты — в `subpath-facts.md`, секция «Первичные доки»):

- Порядок шагов жёсткий: **publish → rewrite base href → cp 404.html → upload**. Скопируешь `404.html` до rewrite — deep link получит `<base href="/">` и белый экран.
- `dotnet publish src/GymTracker -c Release -o publish` (только проект, не solution), артефакт — `publish/wwwroot`. Подтверждено локальным publish на SDK 11.0.101.
- `@v5` — latest major для `upload-pages-artifact` (v5.0.0) и `deploy-pages` (v5.0.1), проверено API 2026-12-15; `checkout` latest — v7.0.1, `setup-dotnet` — v6.1.0 (v6), `configure-pages` — v6.0.0.
- `.nojekyll` не нужен: artifact-деплой Jekyll не гоняет (доки GitHub привязывают его к branch-source; эмпирика blazor-samples — `_framework/*.js → 200` без файла).
- 404.html на project page ищется в корне деплоя (`/BoringGymTrackerApp/404.html`) и отдаётся со статусом 404 — эмпирика mmistakes; на rendering не влияет, SW в проекте нет.
- Относительный URI (`href="record"`) резолвится от `<base href>` (проверено юнит-пробой и эмуляцией Pages: V3). Абсолютный `/record` — корень origin, base href игнорируется.
- `--pathbase` ломает локальный dev-сервер (css/ → 404), поэтому вариант «хардкод в исходнике + `--pathbase`» отклонён; sed не затрагивает `dotnet run`.

## Правки исходников (делает сессия-исполнение, 7 файлов)

Правило записано в CLAUDE.md («Конвенции»). До пуша — приёмка локальным `dotnet run` (localhost:5264): все 4 таба кликаются, тёмная тема, красная страница загрузки/ошибки не ломается.

| Файл | Сейчас | Стало |
|---|---|---|
| `src/GymTracker/wwwroot/manifest.webmanifest:4-5` | `"start_url": "/"`, `"scope": "/"` | `"./"` в обоих |
| `src/GymTracker/Pages/Index.razor:8` | `Navigation.NavigateTo("/record", replace: true);` | `Navigation.NavigateTo("record", replace: true);` |
| `src/GymTracker/Layout/NavMenu.razor:5` | `<a class="tabbar-item @Active("/record")" href="/record">` | `href="record"` (метод `Active("/record")` — **не трогать**, он сам резолвит через `ToAbsoluteUri`) |
| `src/GymTracker/Layout/NavMenu.razor:9,13,17` | `href="/history"`, `"/exercises"`, `"/settings"` | `href="history"`, `"exercises"`, `"settings"` |
| `src/GymTracker/Shared/LoadFailureCard.razor:13` | `href="/settings"` | `href="settings"` |
| `src/GymTracker/Pages/NotFound.razor:6` | `<a href="/">На главную</a>` | `<a href=".">На главную</a>` |

`index.html` не правим: `<base href="/" />` остаётся в исходнике, его заменяет sed в workflow.

## Workflow: `.github/workflows/pages.yml` (новый файл)

```yaml
name: Deploy to GitHub Pages

on:
  push:
    branches: [master]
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
    runs-on: ubuntu-latest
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

      - name: Rewrite base href
        run: |
          sed -i 's|<base href="/" />|<base href="/BoringGymTrackerApp/" />|' publish/wwwroot/index.html
          grep -q '<base href="/BoringGymTrackerApp/" />' publish/wwwroot/index.html || { echo "::error::base href не переписан"; exit 1; }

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

Порядок шагов не менять: publish → rewrite (с post-check) → cp 404.html → upload → deploy. `paths`-фильтра нет (решение 5): push правок `.scratch/` пересобирает ~30 МБ, это цена тихого отказа, на POC приемлемая.

## Чек-лист верификации после первого деплоя

Повторять не раньше, чем через несколько минут после успешного прогона workflow (провижининг Pages — первые минуты могут давать 404). Без токена, по публичному URL:

1. `https://grafsnikers.github.io/BoringGymTrackerApp/` → 200, console без ошибок;
2. `.../BoringGymTrackerApp/_framework/dotnet.*.js` → 200 (страховка от `.nojekyll`-риска);
3. `.../BoringGymTrackerApp/manifest.webmanifest` и `icon-192.png` → 200;
4. deep link `.../BoringGymTrackerApp/settings` (перезагрузка страницы) рендерит «Настройки» (ожидаемый статус 404, тело — приложение);
5. клик по каждому из четырёх табов остаётся внутри `/BoringGymTrackerApp/` (URL не уезжает на корень origin), класс `active` ставится верно;
6. «На главную» из `NotFound` приводит к `/BoringGymTrackerApp/`;
7. `https://grafsnikers.github.io/` (корень origin) — ожидаемый 404;
8. Chrome DevTools → Application → Manifest: `start_url`/`scope` = `/BoringGymTrackerApp/`; отсутствие 512px-иконки — ожидаемо (установка в Chrome по эвристике web.dev не сработает; если установка станет целью — добавить `icon-512.png`).

## Риски первого прогона (непроверяемые до деплоя)

1. **Source = GitHub Actions / Workflow permissions = Read and write**: подтверждены только со слов владельца, анонимный API не отдаёт. При «Read» первый же `deploy-pages` упадёт с 403 «Resource not accessible by integration».
2. **404.html на живом artifact-деплое**: механика подтверждена на чужих сайтах (branch-source + локальная эмуляция), на нашем проекте не проверена — пункты 4, 7 чек-листа.
3. **`_framework/` без `.nojekyll`**: эмпирика blazor-samples опровергла доки .NET, но на нашем сайте не проверено — пункт 2 чек-листа.
4. **URL без завершающего слэша** (`https://grafsnikers.github.io/BoringGymTrackerApp`): 301 на слэш или 404 — сейчас проверить нечего (сайт 404-ит целиком).
5. **Регистр и написание сегмента** на живом Pages: взяты из тикета 03, не проверены.
6. **Сед-паттерн** `s|<base href="/" />|…|`: дословное совпадение с опубликованным `index.html` подтверждено (строка 22 с пробелами ` />`); post-check grep в workflow — страховка.
7. **wasm-tools на `ubuntu-latest`**: в readme runner-образов не упомянут — ожидаемый размер артефакта (~30 МБ) может не совпасть.
8. **Локальный `dotnet run` с относительными href** после правок: приёмка до пуша (см. «Правки исходников»).