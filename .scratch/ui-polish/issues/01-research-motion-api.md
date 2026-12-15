# Research: межстраничные переходы и reduced-motion в Blazor WASM — что реально доступно

Labels: wayfinder:research
Type: research
Status: open
Blocked by: —
AFK: да

## Question

**Факты, без которых тикет 06 (межстраничные переходы) нельзя реализовать, и проверка приёмов, которые используют тикеты 03–05.**

Контекст: приложение — Blazor WebAssembly (.NET 11), сервера нет, `MainLayout.razor` оборачивает `@Body` в один `.content`, который Blazor переиспользует между страницами ⇒ CSS-анимация на навигейшн сама по себе не проигрывается. `App.razor` — чистый `Router` + `FocusOnNavigate`, компонента `Transition` в проекте нет.

Нужны ответы на:

1. **View Transitions API** (`document.startViewTransition`): поддерживается ли в Safari/iOS (с какой версии), что нужно для Blazor WASM (хук на `NavigationManager.LocationChanged` + JS-хелпер в `window.gymtracker`, как уже сделано для `applyTheme`/`focusWeight` в `index.html:30-94`), как совместить с `FocusOnNavigate` и с автофокусом полей, есть ли известные проблемы с WASM-рендером внутри transition.
2. **Альтернатива без API**: fade `.content` через JS-хелпер (навигейшн → снять/навязать класс → ждать `animationend`) — сколько это стоит по коду и рискам (гонки при быстрых тапах, двойной клик по таб-бару).
3. **`prefers-reduced-motion`**: канонический приём (медиа-блок в CSS), поведение `scrollIntoView({behavior:'smooth'})` из `index.html:53-60` под ним (перекрывается ли CSS-блоком или нужен явный check в JS), есть ли смысл учитывать `save-data`/low-power-mode.
4. **Проверка mount-only анимаций**: подтверждение, что CSS `animation` на элементе, который Blazor создал при `AddSet`/`AddExercise`, проигрывается ровно один раз и **не** перезапускается последующими `StateHasChanged` (в т.ч. при добавлении `@key`); что происходит при удалении строки посередине списка без `@key`.
5. iOS Safari: какие свойства реально композитятся (transform/opacity против box-shadow/filter/blur), есть ли смысл вообще пробовать «дорогие» эффекты.

Метод: документация (MDN, web.dev, Microsoft Learn по Blazor), живых токенов и деплоя нет — эмпирику по iOS сделать нельзя, это зафиксировать как ограничение.

## Критерии приёмки

- Файл `.scratch/ui-polish/research-motion-api.md` с ответами по пунктам 1–5, каждый факт — со ссылкой на источник.
- Явный вердикт по тикету 06: **делать / не делать**, и если делать — какой из двух путей (view transitions vs JS fade) и что деградирует на старых iOS.
- Отдельно: готовый к копированию сниппет медиа-блока `prefers-reduced-motion` и рекомендация по JS-скроллу.
- Никаких правок в `src/` — тикет только фиксирует факты.

Источник: разведка 2026-12-15 (агент motion), карта `.scratch/ui-polish/map.md`.