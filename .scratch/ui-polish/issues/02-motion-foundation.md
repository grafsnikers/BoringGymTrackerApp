# Task: моушен-фундамент — токены длительностей и prefers-reduced-motion

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Заложить общий слой моушена, чтобы тикеты 03–06 анимировали через одни и те же значения и все сразу уважали `prefers-reduced-motion`.**

Сейчас в `wwwroot/css/app.css` (473 строки) единственное движение — `transition: stroke-dasharray 0.05s` у кольца сплэш-лоадера (`app.css:463`). `@keyframes`, `animation` и `prefers-reduced-motion` в проекте отсутствуют (проверено grep'ом по `src`, исключая `wwwroot/lib`).

Что сделать:

1. **Токены** в `:root` рядом с палитрой (`app.css:20-32`): длительности (быстрая ~120 мс для тап-фидбэка, базовая ~200 мс для появления, медленная ~320 мс для переходов экрана) и одна кривая (`--ease-out: cubic-bezier(.2, .7, .3, 1)`). Значения — на усмотрение агента, главное: короткие, без пружинящих эффектов, одинаковые для тёмной и светлой темы.
2. **Медиа-блок** `@media (prefers-reduced-motion: reduce)` в конце `app.css`: гасит `animation-duration`/`animation-iteration-count`/`transition-duration`/`scroll-behavior`. Если тикет 01 ещё не закрыт — принять приём «звёздочка» как рабочий и пометить в тикете, что JS-скролл (`index.html:53-60`) под ним не гасится (уточнение — в 01).
3. **Короткий комментарий-шапка** в `app.css` о разделе моушена: где токены, какое правило (анимировать только `transform`/`opacity`; в /record — никаких height/margin из-за `record-keyboard-spacer` и smooth-scroll).

Ограничение: палитру и `--bg` не трогать — `ThemeColorSyncTests` сверяет `--bg` из `app.css` с `index.html` и `manifest.webmanifest`.

## Критерии приёмки

- `dotnet build GymTracker.slnx` — 0 ошибок, 0 предупреждений; `dotnet test src/GymTracker.Tests` — 279/279 (базовая линия), новых падений нет.
- Headless-смоун `/run-gymtracker` (`nav /record expect "Запись тренировки" shot motion-base errors`) — `errors` пуст, скриншоты в тёмной и светлой теме не отличаются по вёрстке.
- В тикете зафиксировано: какие токены введены и какие значения (чтобы 03–06 не выдумывали свои миллисекунды).

Источник: карта `.scratch/ui-polish/map.md`, разведка 2026-12-15.

## Answer

Закрыто 2026-12-15 (task/AFK).

**Введённые токены** (`:root` в `app.css`, рядом с палитрой; одинаковые для обеих тем):

| токен | значение | для чего |
|---|---|---|
| `--motion-fast` | `120ms` | тап-фидбэк (`:active`, нажатия) |
| `--motion-base` | `200ms` | появление элементов (карточки, подсказки, новые строки) |
| `--motion-slow` | `320ms` | смена экрана (переходы страниц) |
| `--ease-out` | `cubic-bezier(0.2, 0.7, 0.3, 1)` | единая кривая |

Тикеты 03–06 берут **только эти значения** — своих миллисекунд не выдумывают.

**Медиа-блок** — в конце `app.css`: приём «звёздочка + `0.01ms !important`» (сниппет из
[research-motion-api.md](../research-motion-api.md) §3, принят как рабочий): гасит
`animation-duration` / `animation-iteration-count` / `transition-duration` / `scroll-behavior`.
**JS-скролл под ним не гасится** (явный `behavior:'smooth'` приоритетнее CSS) — это зафиксировано
комментарием в `app.css` и остаётся на тикет 03: в focusin-хелпере `index.html` matchMedia-check
сниппет уже готов (research §3 «JS-скролл»).

**Комментарий-шапка** раздела моушена — в том же месте, что токены: правила «только
transform/opacity», «в /record никаких height/margin», «анимации mount-only».

Палитра и `--bg` не тронуты.

Проверка: `dotnet build GymTracker.slnx` — 0/0; `dotnet test src/GymTracker.Tests` — 279/279;
headless-смоун `nav /record expect "Запись тренировки" shot … theme` в тёмной и светлой теме —
вёрстка идентична (различается только палитра), `console errors: нет`. Скриншоты:
`%TEMP%/gymtracker-shots/motion-base-dark.png`, `motion-base-light.png`.

Новых тикетов не всплыло.