# PWA-манифест и полноэкранный режим на /record — оставить или откатить?

Labels: wayfinder:grilling
Type: grilling
Status: resolved
Blocked by: —
AFK: нет (HITL — grilling, вопрос владельцу)

## Question

**Вопрос владельцу: оставить ли PWA (манифест + standalone-режим на iOS) и полноэкранный режим на /record, или откатить? Ничего не удалять молча — фичи сидят в коде и вводились намеренно, но ни одного решения о них в трекере нет.**

### Контекст (ревью 2026-12-14, находка P1 — scope creep)

В коде есть возможности, которые не покрыты ни одним тикетом 01–15 и не зафиксированы в map.md:

- **PWA/standalone** (коммит 2783e9d, 2026-12-13: «Добавить PWA-манифест для standalone-режима на iOS» — ярлык «На экран Домой» без манифеста привязан к точному URL, переходы iOS выносит в Safari с панелями):
  - `src/GymTracker/wwwroot/manifest.webmanifest` (display: standalone — :6; цвета темы :8-9);
  - `src/GymTracker/wwwroot/index.html:9-14` (link на манифест + meta `apple-mobile-web-app-*`).
- **Полноэкранный режим** (коммит 731ba6d «Добавить fullscreen-режим и доступ с телефона по HTTPS»):
  - `src/GymTracker/Pages/Record.razor:8-12` — кнопка ⛶ «Полноэкранный режим» в шапке страницы;
  - `src/GymTracker/wwwroot/index.html:82-110` — хелперы `gymtracker.isFullscreen` / `toggleFullscreen` (на iOS — alert с инструкцией «На экран „Домой“»);
  - `src/GymTracker/wwwroot/css/app.css:117-127` — класс `.btn-fs`;
  - `src/GymTracker/wwwroot/icon-192.png` — лежит в wwwroot, но манифест его не использует (иконка — favicon.png).

При этом в map.md «Decisions so far» записей про PWA/fullscreen нет, а Destination и «Out of scope» говорят только про хостинг вне POC. CLAUDE.md-ограничения их тоже не упоминают.

### Варианты решения

1. **Оставить** — тогда записать решение в map.md «Decisions so far» (манифест нужен для «На экран Домой» на iOS, коммит 2783e9d; fullscreen-кнопка — для записи с телефона) и resolve-ить хвост с `icon-192.png` (подключить к манифесту или удалить).
2. **Откатить** — удалить manifest.webmanifest, строки index.html:9-14, кнопку Record.razor:8-12, хелперы index.html:82-110, `.btn-fs`, icon-192.png; записать откат в map.md.
3. **Смешанное** — оставить одно, откатить другое (например, manifest нужен iOS, fullscreen-кнопка лишняя).

### Критерии приёмки

- Решение владельца записано в map.md («Decisions so far»), тикет закрыт.
- Если откат (полный или частичный): `dotnet build src/GymTracker` — 0 ошибок / 0 warnings; `dotnet test` — все 218 тестов зелёные; grep по `src/GymTracker` (без wwwroot/lib) не находит `toggleFullscreen|isFullscreen|btn-fs|manifest.webmanifest`; live-проверка без ошибок консоли (ошибки драйвера run-gymtracker пустые).
- Если оставить: изменения кода не нужны; запись в карте содержит файлы/строки из списка выше.

Источник: ревью 2026-12-14 (находка P1)

## Answer

**Решение владельца (grilling, 2026-12-14): смешанное — манифест оставить, fullscreen-кнопку откатить; хвост icon-192.png закрыт подключением к манифесту.**

1. **PWA-манифест остаётся** (вариант 3 тикета): `manifest.webmanifest` + meta-теги в index.html — основа «На экран Домой» на iOS без панелей Safari.
2. **Fullscreen-кнопка откатана** (на iPhone она давала лишь alert-инструкцию «Добавить на экран Домой», в standalone-режиме избыточна; на десктопе POC не нужна):
   - `Pages/Record.razor` — убраны кнопка ⛶ и обёртка `.page-title-row` (заголовок теперь просто `<h1 class="page-title">`, как на остальных страницах);
   - `wwwroot/index.html` — убраны хелперы `gymtracker.isFullscreen` / `toggleFullscreen` (+ `fsSupported`, alert-инструкция iOS);
   - `wwwroot/css/app.css` — убраны `.page-title-row`, `.page-title-row .page-title`, `.btn-fs` (`.page-title` сохранил `margin-bottom: 1rem` — отступ вёрстки идентичен).
3. **icon-192.png подключён к манифесту**: файл 192×192 лежал в wwwroot без применения, пока манифест указывал на favicon.png 32×32 (крошечная иконка ярлыка). Теперь `icons[0] = { src: icon-192.png, sizes: "192x192" }`; favicon.png остаётся иконкой вкладки браузера.
4. **Добавлен `<link rel="apple-touch-icon" href="icon-192.png" />`** в index.html: iOS при «На экран Домой» берёт иконку оттуда, а не из манифеста (иначе — скриншот страницы).

**Проверка** (верификация тремя агентами, workflow `verify-ticket-16`): build 0/0; `dotnet test src/GymTracker.Tests` — 222/222 зелёных; grep по src/тестам/README/GLOSSARY не находит `toggleFullscreen|isFullscreen|btn-fs|page-title-row|⛶`; manifest — валидный JSON, sizes соответствует реальному PNG; live-смоун (драйвер run-gymtracker + playwright-скрипт `.scratch/verify-16/check-record.mjs`, viewport 390×844): /record рендерится, `.btn-fs`/`.page-title-row` в DOM count=0, `window.gymtracker.toggleFullscreen`/`isFullscreen` === undefined, manifest.webmanifest / icon-192.png / favicon.png → 200, console errors пустые, exit 0; адверсарий по диффу регрессий не нашёл.

**Известный хвост (принят, не блок)**: в манифесте только одна иконка 192×192 — без 512×512 и maskable. Для iOS-сценария POC достаточно (apple-touch-icon + манифест); если PWA когда-нибудь ставится на Android — добавить вариант 512×512. Также iOS может наложить глос на иконку (нет `-precomposed`-варианта) — косметика.

Изменения не закоммичены на момент записи resolution (коммит — по команде владельца).