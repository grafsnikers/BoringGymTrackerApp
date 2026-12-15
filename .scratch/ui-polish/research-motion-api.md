# Research: межстраничные переходы и reduced-motion в Blazor WASM — что реально доступно

Тикет: `issues/01-research-motion-api.md`. Дата: 2026-12-15. Метод: только документация
(MDN, web.dev, Microsoft Learn, WebKit blog, caniuse, исходники Blazor, issue-трекер aspnetcore).
Живых iOS/деплоя нет — эмпирика по iOS Safari не проверена (см. «Ограничения метода»).
Правок в `src/` нет.

## Вердикт по тикету 06 (кратко)

**Делать, через View Transitions API, минимальный кросс-фейд, с фолбэком «мгновенная смена
экрана» (не JS-fade).** Обоснование и детали — в разделах 1–2.

---

## 1. View Transitions API (`document.startViewTransition`)

### Поддержка Safari/iOS

- Однодокументные (same-document/SPA) view transitions: **Safari 18.0+, iOS Safari 18.0+**,
  Chrome/Edge 111+, Samsung Internet 23+, Firefox 144+ (143 — выключен по умолчанию).
  Глобальное покрытие на 2026-12-15 — **93.33%**. Источник: <https://caniuse.com/view-transitions>.
- На iOS < 18 API нет вовсе: фолбэк обязателен. Канонический паттерн фолбэка (feature detection):
  `if (!document.startViewTransition) { updateTheDOMSomehow(); return; }` — MDN
  <https://developer.mozilla.org/en-US/docs/Web/API/View_Transitions_API/Using>.
- Элементные (element-scoped) переходы и `@view-transition`/`view-transition-class` — более
  свежая часть API; перед использованием в тикете 06 сверить поддержку отдельно на caniuse
  (в проверенной таблице caniuse зафиксирован именно single-document API — эмпирику по
  element-scoped на Safari 18 не делал).

### Как API работает (для Blazor WASM это важно)

- MDN, «Using the View Transition API»
  (<https://developer.mozilla.org/en-US/docs/Web/API/View_Transitions_API/Using>):
  - SPA-переход запускается колбэком: `document.startViewTransition(() => обновитьDOM())`.
    Браузер снимает статичный снапшот старого состояния, вызывает колбэк (DOM меняется),
    снимает «живой» снапшот нового, проигрывает анимацию и уничтожает снапшоты
    (`ViewTransition.finished`).
  - **Анимация по умолчанию — кросс-фейд (opacity 1→0 / 0→1)**, без translate/scale —
    т.е. дефолт уже соответствует правилу «только opacity» из тикета 02.
  - Дублирующийся `view-transition-name` у двух отрисованных элементов ⇒ `ViewTransition.ready`
    отклоняется и **переход пропускается** (skip).
  - Если документ скрыт (фон/минимизировано) при вызове `startViewTransition()` — переход
    **полностью пропускается**.
  - Активный переход доступен как `document.activeViewTransition` — через него можно guards
    против параллельных запусков (см. гонки, тикет 06).
- MDN прямо предупреждает про a11y-ловушки: когда старое и новое содержимое сосуществуют,
  возможны «loss of reading position, focus confusion, strange live region announcements» —
  <https://developer.mozilla.org/en-US/docs/Web/API/View_Transitions_API>.

### Blazor WASM: готовой интеграции нет, ручная — это норм

- Issue **dotnet/aspnetcore#47164 «View Transitions API with Blazor WASM»** (закрыт
  2026-11-06 как backlog, слит в **#10389 «Introduce the concept of state transitions in
  Blazor to allow for e.g. animations»** — открыт, метки `feature-blazor-builtin-components`,
  `Priority:2`, `affected-few`): встроенной поддержки в фреймворке **нет**; команда следит за
  темой, но не раньше. Источники:
  <https://github.com/dotnet/aspnetcore/issues/47164>, <https://github.com/dotnet/aspnetcore/issues/10389>.
- Позиция команды Blazor (javiercn, MEMBER, 2023-03-13, там же): «Proper integration likely
  requires a feature in the framework… What you are doing right now is probably fine» — т.е.
  JS-хелпер + хук на навигацию — приемлемый путь, «silver bullet» не ожидается.
- **Известная проблема из того же issue (автор Erakx): плейсхолдеры загрузки.** «The problem
  is when there is "placeholder" when loading data. ShouldRender false does not stop the
  Blazor rendering of the placeholder». Для GymTracker это прямо применимо: все страницы
  грузят данные в `OnInitializedAsync` (напр. `Record.razor:228-285` — `Github.ListWorkoutsAsync()`
  → пока грузится, рендерится «Загружаю тренировки…» `Record.razor:39-42`). Переход
  анимирует **плейсхолдер целевой страницы**, реальный контент приедет вторым шагом после
  завершения анимации. Это не блокер, но эффект «двухступенчатого» появления — учитывать в 06.
- Хук на навигацию: у проекта уже есть прецедент JS-хелперов в `window.gymtracker`
  (`index.html:30-94`: applyTheme/focusWeight/activeValue/blurActive). Технически путь такой:
  `NavigationManager.LocationChanged` (или JS-слушатель) → `startViewTransition(() =>
  рендерBlazor-уже-произошёл)`. **Нюанс тайминга не проверен эмпирически**: в WASM рендер
  Blazor при клике по `<a>` синхронен в пределах задачи (в отличие от Server), но подтверждать
  это headless-прогоном тикета 06, а не документацией.
- `FocusOnNavigate` (`App.razor:4`): «After navigating from one page to another, sets focus to
  an element matching a CSS selector» — <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.components.routing.focusonnavigate?view=aspnetcore-10.0>.
  Фокус ставится на новый DOM (новый снапшот — «живой», MDN Using), поэтому конфликт теоретически
  возможен, но документацией не запрещён; проверять в 06 вместе с автофокусом `focusWeight`.

## 2. Альтернатива без API: JS-fade `.content`

- Механика тривиальна и Baseline-совместима: класс с `@keyframes` (opacity), снятие/навязывание
  класса, `animationend` для разблокировки (`AnimationEvent`; MDN «Using CSS animations»,
  секция «Using animation events» — <https://developer.mozilla.org/en-US/docs/Web/CSS/CSS_animations/Using_CSS_animations>).
- Цена/риски (аналитика, не документация): ~15–25 строк JS + CSS; **гонки при быстрых тапах по
  тап-бару** требуют guard-флага; `animationend` может не прийти, если анимация не запускалась
  (элемент скрыт, `display:none`) или вкладка невидима — MDN отмечает, что в скрытых вкладках
  браузер снижает частоту обновления анимаций, — нужен таймаут-разблокировка, иначе «залипание»
  в полупрозрачном состоянии (прямой критерий приёмки тикета 06).
- Главное преимущество: работает на **всех** iOS (нет зависимости от API) — деградации нет.
- Вывод: JS-fade оправдан только как запасной путь, если интеграция View Transitions с
  Blazor-рендером провалит headless-проверку тикета 06. Самостоятельно выбирать его не
  рекомендую — больше кода и два новых класса отказов (гонки, пропавший `animationend`) ради
  покрытия iOS < 18, где фолбэк «мгновенная смена» уже приемлем.

## 3. `prefers-reduced-motion`

- Семантика: `reduce` / `no-preference`; `@media (prefers-reduced-motion)` эквивалентен
  `@media (prefers-reduced-motion: reduce)`. На iOS настройка: Settings > Accessibility >
  Motion. Baseline widely available (с января 2020). MDN:
  <https://developer.mozilla.org/en-US/docs/Web/CSS/@media/prefers-reduced-motion>.
- Поддержка WebKit: реализована в **Safari 10.1** (2017) — WebKit blog «New Web Features in
  Safari 10.1» и статья «Responsive Design for Motion»
  (<https://webkit.org/blog/7551/responsive-design-for-motion/>). Там же: паттерн JS-проверки
  через `window.matchMedia('(prefers-reduced-motion)')` + слушатель изменений; список
  вестибулярных триггеров (scaling/zoom, spinning, параллакс, периферийное движение);
  «Don't Reduce Too Much» — гасить только триггерные эффекты, кросс-фейд без движения допустим.
- **`scrollIntoView({behavior:'smooth'})` из `index.html:53-60` CSS-блоком НЕ гасится.**
  MDN (<https://developer.mozilla.org/en-US/docs/Web/API/Element/scrollIntoView>): `behavior:
  'auto'` — «determined by the computed value of the scroll-behavior CSS property»; явный
  `'smooth'` имеет приоритет над CSS. Вывод: медиа-блок `html { scroll-behavior: auto }`
  на существующий код не подействует — **нужен явный check в JS** (matchMedia в момент вызова;
  настройка может измениться в сессии, matchMedia — live-запрос).

### Сниппет медиа-блока (готов к копированию в конец `app.css`, тикет 02)

```css
/* ---- Моушен: prefers-reduced-motion ----
   Гасим всю анимацию и трэнзиции; scroll-behavior: auto — для явного behavior:'smooth'
   в JS не срабатывает (приоритет опции над CSS), поэтому focusin-хелпер в index.html
   дополнительно проверяет matchMedia('(prefers-reduced-motion: reduce)').matches. */
@media (prefers-reduced-motion: reduce) {
  *, *::before, *::after {
    animation-duration: 0.01ms !important;
    animation-iteration-count: 1 !important;
    transition-duration: 0.01ms !important;
    scroll-behavior: auto !important;
  }
}
```

Замечание: сам медиа-блок и его семантика — из MDN (приведённая выше); конкретный приём
«звёздочка + 0.01ms !important» — широко известная community-конвенция (её же просит тикет 02
принять как рабочий), первоисточником не является. Проверено: только по документации. Альтернатива строже:
`animation: none !important; transition: none !important;` — если 0.01ms покажется костылём.

### JS-скролл (правка focusin-хелпера, тикет 03)

```js
// в focusin-хелпере (index.html:53-60) вместо behavior: 'smooth':
var reduceMotion = matchMedia('(prefers-reduced-motion: reduce)');
el.scrollIntoView({ block: 'center', behavior: reduceMotion.matches ? 'auto' : 'smooth' });
```

### save-data / low-power-mode

- `NetworkInformation.saveData`: MDN — «Limited availability. This feature is not Baseline
  because it does not work in some of the most widely-used browsers» (Safari/iOS не поддерживают):
  <https://developer.mozilla.org/en-US/docs/Web/API/NetworkInformation/saveData>,
  <https://developer.mozilla.org/en-US/docs/Web/API/Network_Information_API>.
- Стандартного web-API для iOS Low Power Mode нет (в просмотренных MDN/WebKit-источниках не
  упоминается; доказываемо только отсутствие, не наличие). Вывод: единственный сигнал,
  доступный вебу на iOS, — `prefers-reduced-motion`; account'ировать save-data/энергосбережение
  отдельной логикой смысла нет (для POC с локальными CSS-анимациями трафик и так не зависит
  от моушена).

## 4. Mount-only анимации: подтверждение по диффингу Blazor

- Дифф: «The Blazor framework processes a component internally as a render tree… Blazor
  compares the new render tree against the previous render tree and applies any modifications
  to the browser's DOM» — MS Learn,
  <https://learn.microsoft.com/en-us/aspnet/core/blazor/components/>.
- Алгоритм — исходники **RenderTreeDiffBuilder.cs**
  (<https://github.com/dotnet/aspnetcore/blob/main/src/Components/Components/src/RenderTree/RenderTreeDiffBuilder.cs>):
  - «If there's a key on either side, prefer matching by key not sequence»: при наличии `@key`
    сопоставление идёт по ключу через словарь (`BuildKeyToInfoLookup`); совпал ключ — `Match`,
    ключ только в старом дереве — `Delete`, только в новом — `Insert`, ключ в обоих — «It's a
    move… re-order the frames» (**узел перемещается, не пересоздаётся**).
  - Без ключей — сопоставление по позиции/последовательности фреймов; `Match` патчит только
    изменившиеся атрибуты/текст, DOM-узел переиспользуется.
- Следствия (вывод из исходников + стандартной модели CSS-анимаций; эмпирически не гонялось):
  - **Новый элемент** (`AddSet`/`AddExercise` — добавление в конец, `Record.razor:355, 306`) ⇒
    `Insert` ⇒ новый DOM-узел ⇒ mount-only `@keyframes` проигрывается **ровно один раз**.
  - **Последующие `StateHasChanged`** (в т.ч. каждый тик автосейва, `Record.razor:225`
    `StateChanged += StateHasChanged`) ⇒ `Match` на существующих узлах, анимационные свойства
    не трогаются ⇒ анимация **не перезапускается**. Перезапуск возможен только если дифф
    пересоздаст узел (смена/снятие `@key`, смена `animation-name`) — этого в планах тикетов
    03–05 нет.
  - **Удаление строки посередине списка без `@key`**: сопоставление позиционное — удалённый
    узел удаляется, выжившие переиспользуются с патчем содержимого ⇒ анимации у выживших
    **не перезапускаются** и не проигрываются заново. С `@key` (стабильный id) — то же по ключу.
  - Обратная сторона без `@key`: если узел с анимацией переиспользуется диффом под **другой**
    контент (сдвиг списка), анимация не проигчается второй раз — для mount-only это как раз
    безопасно, но стоит знать.
- Проверочный эксперимент для тикета 03 (дешёвый, headless): добавить подход → сменить тему
  (.StateHasChanged всего дерева) → убедиться, что анимация строки не мигает заново.

## 5. iOS Safari: что композитится, стоит ли пробовать «дорогие» эффекты

- web.dev «How to create high-performance CSS animations»
  (<https://web.dev/articles/animations-guide>): «Where possible, restrict animations to
  opacity and transform to keep animations on the compositing stage»; избегать свойств,
  триггерящих layout/paint; «anything that involves a blur (like a shadow, for example) takes
  longer to paint than drawing a red box»; `will-change` — только при найденной проблеме.
- WebKit подтверждает ту же модель: CSS transforms/animations — «an abstraction of Core
  Animation concepts» (т.е. transform/opacity мапятся на композиторский слой Core Animation),
  <https://webkit.org/blog/7551/responsive-design-for-motion/>.
- Специфичной для iOS Safari первичной документации по композитингу нет; вывод переносной с
  общевебовых рекомендаций (см. «Ограничения метода»).
- Практический вывод для тикетов 03–06: анимировать только `transform`/`opacity`;
  `box-shadow`/`filter: blur()` в анимации — перерисовка каждого кадра, на iOS-железе POC
  это лишний риск; «дорогие» эффекты (blur-глоу, анимация теней, scale больших площадей)
  не пробовать — последний пункт ещё и вестибулярный триггер (WebKit, там же).

## Ограничения метода

1. **Ничего не проверялось в браузере** — всё по документации/исходникам. Эмпирика по iOS
   Safari (в т.ч. реально ли кросс-фейд VT на iOS 18 в PWA-контексте) невозможна: живых
   iOS/деплоя у агентов нет.
2. Тайминг «LocationChanged → рендер Blazor → снимок VT» в WASM не подтверждён ни
   документацией, ни экспериментом; риск плейсхолдера задокументирован в #47164, но поведение
   именно GymTracker (кэш GitHubClient) не проверено.
3. Взаимодействие VT с `FocusOnNavigate` и `focusWeight` (фокус/скролл под оверлеем) —
   аналитический вывод, требует headless-проверки в тикете 06.
4. Элементные VT (`element.startViewTransition`, `view-transition-class`) не сверялись по
   caniuse отдельно — использовать не рекомендовал бы без проверки.
5. Guidance по композитингу — с web.dev (Chromium-центричный), для WebKit перенос по
   общности модели рендеринга, не по iOS-специфичному источнику.
6. «Анимация не перезапускается при Match» — вывод из кода диффа + модели CSS-анимаций;
   дешёвая проверка описана в разделе 4.

## Источники

- https://developer.mozilla.org/en-US/docs/Web/API/View_Transitions_API
- https://developer.mozilla.org/en-US/docs/Web/API/View_Transitions_API/Using
- https://caniuse.com/view-transitions
- https://github.com/dotnet/aspnetcore/issues/47164 ; https://github.com/dotnet/aspnetcore/issues/10389
- https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.components.routing.focusonnavigate?view=aspnetcore-10.0
- https://learn.microsoft.com/en-us/aspnet/core/blazor/components/
- https://github.com/dotnet/aspnetcore/blob/main/src/Components/Components/src/RenderTree/RenderTreeDiffBuilder.cs
- https://developer.mozilla.org/en-US/docs/Web/CSS/@media/prefers-reduced-motion
- https://webkit.org/blog/7551/responsive-design-for-motion/
- https://developer.mozilla.org/en-US/docs/Web/API/Element/scrollIntoView
- https://developer.mozilla.org/en-US/docs/Web/API/Network_Information_API ; .../NetworkInformation/saveData
- https://web.dev/articles/animations-guide
- https://developer.mozilla.org/en-US/docs/Web/CSS/CSS_animations/Using_CSS_animations

Локальные привязки (код проекта): `src/GymTracker/wwwroot/index.html:30-94` (window.gymtracker,
focusin+scrollIntoView 53-60), `:105-111` (сплэш), `src/GymTracker/Layout/MainLayout.razor`
(`.content` переиспользуется), `src/GymTracker/App.razor` (Router + FocusOnNavigate),
`src/GymTracker/Pages/Record.razor:39-42, 58-63, 228-285, 306, 355` (плейсхолдер загрузки,
`.set-row` без @key, автосейв→StateHasChanged, AddExercise/AddSet), `src/GymTracker/wwwroot/css/app.css`
(токенов моушена пока нет, дефолтный кросс-фейд VT не конфликтует ни с чем).