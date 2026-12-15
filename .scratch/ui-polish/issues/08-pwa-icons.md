# Task: иконки PWA из логотипа — 192/512/maskable/apple-touch/favicon + манифест

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Разложить новый знак по всем местам, где сегодня стоит дефолтный «@» Blazor, и закрыть известный хвост тикета 16 карты POC («без 512×512/maskable — для Android-сценария вернуться)**.

Состояние сейчас:

- `wwwroot/manifest.webmanifest:8-15` — одна иконка `icon-192.png`, `purpose: any`; 512 нет, maskable нет, apple-touch-icon в манифесте нет.
- `wwwroot/index.html:18` — `<link rel="apple-touch-icon" href="icon-192.png">` (192 на iOS, прозрачный).
- `wwwroot/index.html:26` — `<link rel="icon" type="image/png" href="favicon.png">` (32×32).
- `.github/workflows/pages.yml` копирует весь `publish/wwwroot` ⇒ новые файлы деплоятся без правок workflow; URI — **относительные** (приложение в подпути `/BoringGymTrackerApp/`, base href подставляет sed в workflow).
- `.scratch/gh-pages-hosting/spec-deploy.md`, чек-лист п.8: без 512 установка в Chrome не срабатывает.

Что сделать:

1. Сгенерировать из SVG (тикет 07): `icon-192.png`, `icon-512.png`, `icon-maskable-512.png` (фон `--bg` #101418, значок в safe zone), `apple-touch-icon.png` 180×180 с **непрозрачным** фоном (iOS иначе зальёт прозрачное тёмным сам — лучше заранее), `favicon.png` 32×32 (перезаписать заглушку). Инструменты: `python` + Pillow (LANCZOS) либо растеризация через headless Edge; скрипт-генератор положить в `.scratch/ui-polish/icon-gen/` (по образцу прошлых харнессов `verify-13/`, `loader-check/`), чтобы наборы можно было пересобрать после правки знака.
2. Прописать в `manifest.webmanifest`: 192 (`any`), 512 (`any`), 512 (`maskable`) — и решить, дублировать ли 192 в apple-touch (обычно нет: iOS берёт meta-линк).
3. Обновить `index.html`: `apple-touch-icon` → новый 180×180, `favicon` → новый 32×32 (или SVG, если решим, что браузеры его принимают; PNG надёжнее для старых Safari).
4. Удалить/заменить старые заглушки, если они больше не нужны (решение — в тикете; файл в истории не удаляется).

Жёсткое ограничение: **палитру и `--bg` не менять**. Если по ходу всплывает необходимость — `ThemeColorSyncTests.cs:41-88` сверяет `--bg` из `app.css` с `meta[name=theme-color]` + inline-скриптом в `index.html` и с `background_color`/`theme_color` манифеста; рассинхрон роняет тесты `IndexHtml_ThemeColors_MatchAppCssBackgrounds` и `Manifest_Colors_MatchDarkBackground`.

## Критерии приёмки

- `dotnet build GymTracker.slnx` — 0/0; `dotnet test src/GymTracker.Tests` — 279/279 зелёных (включая `ThemeColorSyncTests`).
- Headless `/run-gymtracker`: `errors` пуст; манифест и все иконки отдаются 200 (проверить HTTP-коды, как в смоуне тикета 16: manifest/icon 200).
- Скриншот «иконка на рабочем столе» смоделировать нельзя (нет деплоя) — вместо этого: рендер maskable-варианта под круговой маской в headless и приложить скриншот.
- В `## Answer`: список файлов, размеры, `purpose`, путь к скрипту-генератору; отметить, что хвост тикета 16 закрыт.

Источник: карта `.scratch/ui-polish/map.md`; тикет 16 карты `.scratch/gym-tracker-poc/`; разведка 2026-12-15.

## Answer

Реализовано 2026-12-15 (task/AFK). Знак тикета 07 (`wwwroot/icon.svg`) разложен
по всем местам иконки; **хвост тикета 16 карты POC («без 512×512/maskable —
для Android-сценария вернуться») закрыт** — 512 any + 512 maskable в манифесте
есть, установка в Chrome не блокируется (п.8 чек-листа spec-deploy.md).

**Генератор**: `.scratch/ui-polish/icon-gen/gen.mjs` (`node gen.mjs [outDir]`,
по умолчанию `out/`). Растеризация — headless Edge (Playwright из node_modules
скилла run-gymtracker, отдельной установки нет): на каждый вариант рендерится
страница size×size с инлайновым SVG; «с фоном» — `rect 512×512 fill #101418`
первым дочерним элементом (recipe тикета 07), прозрачные — `omitBackground`.
После правки знака набор пересобирается и копируется в wwwroot одним прогоном.
Дополнительно скрипт кладёт в out/ `maskable-circle-preview.png` (маска) и
`manifest-expected.webmanifest` (памятка состава манифеста).

**Файлы в wwwroot** (размер, режим, purpose):

| файл | размер | фон | где |
|---|---|---|---|
| `favicon.png` | 32×32 | прозрачный | `index.html` rel=icon (заглушка перезаписана на месте) |
| `icon-192.png` | 192×192 | прозрачный | манифест, `any` (заглушка перезаписана на месте) |
| `icon-512.png` | 512×512 | прозрачный | манифест, `any` |
| `icon-maskable-512.png` | 512×512 | `#101418` | манифест, `maskable` |
| `apple-touch-icon.png` | 180×180 | `#101418` | `index.html` rel=apple-touch-icon |

Решения: (1) 192 **не** дублируется в apple-touch — iOS берёт meta-линк,
дубль в манифесте только вес; (2) favicon остаётся PNG 32×32, не SVG — PNG
надёжнее для старых Safari; (3) заглушки не удаляются отдельно, а перезаписаны
на месте (те же имена) — в истории файл остаётся, в wwwroot лишних копий нет.
Палитра не тронута (`ThemeColorSyncTests` зелёные).

**Проверки**: build 0/0; `dotnet test` 279/279; live-сервер: все семь ассетов
(манифест + пять PNG + SVG) — HTTP 200 с ожидаемыми размерами; headless-смоун
`/record` (driver.mjs) — `errors` пуст, exit 0; maskable под круговой маской —
знак целиком внутри круга, safe zone соблюдена
(`.scratch/ui-polish/icon-gen/out/maskable-circle-preview.png`).