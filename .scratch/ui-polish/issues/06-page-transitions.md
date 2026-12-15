# Task: межстраничные переходы (по вердикту тикета 01)

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: 02-motion-foundation.md (01 закрыт 2026-12-15)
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

**Факты уже есть** (тикет 01 закрыт): вердикт — **делать через View Transitions API**, детали, засады (плейсхолдер загрузки, тайминг VT в WASM) и чек-лист проверок — в [research-motion-api.md](../research-motion-api.md), разделы 1–2 и «Ограничения метода». Пункт «если тикет 01 признал целесообразным» снят: делать.

## Answer

Реализовано 2026-12-15 (task/AFK) через View Transitions API (вердикт тикета 01). Доменной
логике нечего: правки — только `index.html` (JS-хелпер) и `app.css` (блок `::view-transition`).

**Что сделано:**

- `index.html` — `startNavigationTransition`: capture-слушатель кликов по внутренним ссылкам
  (без `preventDefault` — навигацию выполняет сам Blazor; исключаем модификаторы, `target`,
  `download`, `#`, внешние схемы) + `popstate` (кнопка «назад»/«вперёд»). Обёртка
  `document.startViewTransition` — дефолтный кросс-фейд (только opacity — правило токенов 02).
  Фолбэки: нет API (iOS < 18) — мгновенная смена; `prefers-reduced-motion: reduce` — перехода
  нет (matchMedia в момент клика, как у focusin-скролла). Гонка быстрых тапов: активный переход
  скипается (`skipTransition()` с feature-detect старого `skip()`); `vt.ready.catch` — unhandled
  rejection не падает в консоль.
- `app.css` — `::view-transition-old/new(root)`: `--motion-slow` (токен :root описан как
  «смена экрана») + `--ease-out` вместо дефолтных 250 ms/ease. Reduced-motion: звёздочка
  медиа-блока на псевдо-дерево не действует, но JS-чек не даёт переходу запуститься вовсе.

**Засады, найденные headless-отладкой** (`.scratch/page-vt/debug.mjs`, обе в research не предвидены):

1. Chromium **откладывает колбэк** VT на следующий таск: Blazor рисует новую страницу +14 мс
   после клика, колбэк исполняется лишь +18 мс — наблюдатель «внутри» колбэка мутации упустил бы
   (callback висел до 500-мс страховки; rAF-версия висела 4 с до abort «DOM update timed out»).
   Итог: gate (Promise + MutationObserver с фильтром `childList` — attribute-мутации тиков
   автосейва /record сменой страницы не являются) создаётся **до** `startViewTransition`.
2. Эволюция API: в свежем Chromium `ViewTransition.skip()` переименован в `skipTransition()`
   (появились `updateCallbackDone`/`transitionRoot`/`waitUntil`) — research предупреждал про
   element-scoped, а переименовало whole-document метод; в коде feature-detect обоих имён.

**Проверки (критерии приёмки):** build 0/0; тесты 279/279; харнесс `.scratch/page-vt/check.mjs`
— **PASS**: переход по тапу тап-бара запускает VT, фокус FocusOnNavigate — h1 новой страницы,
два клика в одном таске — 1 skip / 3 finished без «залипания» (`activeViewTransition` → null),
reduced-motion — VT не вызывается (навигация работает), отсутствие API (эмуляция iOS < 18 через
`delete Document.prototype.startViewTransition`) — мгновенная смена; console errors / pageerror /
HTTP ≥ 400 пусты во всех трёх сценариях. Acceptance-флоу драйвера `record → history → exercises`
— exit 0, «console errors: нет». Workflow-верификация тремя линзами (correctness / regression /
completeness) — находок нет (run `wf_f3860e51-dba`). Скриншот середины кросс-фейда для
пост-фактум ревью — `%TEMP%/gymtracker-shots/page-vt-mid.png`.

**Не сделано (осознанно):** программные `NavigateTo` из C# (например, после сохранения настроек)
не оборачиваются — слушатели живут на клике и popstate; критерием тикета не требовалось.
Эффект «двухступенчатого» появления (плейсхолдер целевой страницы анимируется, реальные данные
приезжают вторым шагом — #47164 из research) принят как есть.