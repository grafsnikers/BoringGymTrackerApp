# Task: межстраничные переходы (по вердикту тикета 01)

Labels: wayfinder:task
Type: task
Status: open
Blocked by: 01-research-motion-api.md, 02-motion-foundation.md
AFK: да

## Question

**Сделать переход между экранами плавным — если тикет 01 признал это целесообразным. Тикет может быть закрыт как «не делать» без правок в коде.**

Контекст: `MainLayout.razor` оборачивает `@Body` в один `.content`, Blazor переиспользует DOM между страницами ⇒ CSS-анимация на навигейшн сама не проигрывается; компонента `Transition` в проекте нет, `App.razor` — чистый `Router` + `FocusOnNavigate`. Два пути (сравнение — в тикете 01): View Transitions API (`document.startViewTransition`, iOS 18+) против JS fade-хелпера в `window.gymtracker` (там же уже живут `applyTheme`/`focusWeight`/`blurActive`, `index.html:30-94`).

Обязательные проверки, если делать:

- Гонки при быстрых тапах по тап-бару (два навигейшна подряд) — переход не должен «залипать» в полупрозрачном состоянии.
- `FocusOnNavigate` и автофокус `focusWeight` после «+ Добавить упражнение» (`Record.razor`) — переход не должен ломать фокус/скролл.
- Деградация на iOS < 18 (нет API) — мгновенная смена экрана, без ошибок консоли.
- `prefers-reduced-motion: reduce` — перехода нет.

## Критерии приёмки

- Либо реализация (build 0/0, тесты зелёные, headless `nav /record → /history → /exercises` с `errors` пустым), либо явное «не делать» с причиной в `## Answer` и зачиркнутым пунктом на карте.
- Никаких правок в доменной логике; изменения — CSS + при необходимости JS-хелпер в `index.html`.

Источник: карта `.scratch/ui-polish/map.md`; заблокирован research-тикетом намеренно — не начинать без фактов.