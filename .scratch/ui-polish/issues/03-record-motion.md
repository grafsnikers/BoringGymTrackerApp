# Task: анимации /record — статус автосохранения, новый подход, новая карточка

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: 02-motion-foundation.md
AFK: да

## Question

**Оживить главный экран приложения: там, где пользователь добивается результата (подход → автосейв), сейчас нет никакого отклика.**

Точки (по разметке `Pages/Record.razor`):

1. **Индикатор автосохранения** (`Record.razor:10-32`, `.save-status` в `app.css:193-222`): блок появляется и меняет состояние Pending → Saving → Saved → Error без движения. Кандидаты: появление — fade/slide-down; на Pending — мягкая пульсация; на Saved — «pop» галочки (1 раз, не looping); на Error — появление без dramatism. Смена класса идёт через `StatusClass` (`Record.razor:287-293`).
2. **Новый подход** (`Record.razor:56-63`, `.set-row`): строка появляется молча. Кандидат: slide-in + короткая подсветка фона. **Осторожно**: `.set-row` рендерится без `@key` — Blazor диффит по позиции; решить, добавлять ли `@key` (и какой — у `WorkoutSet` нет стабильного id), или ограничиться анимацией только хвостовой вставки.
3. **Новая карточка упражнения** (`AddExerciseAsync`, `Record.razor:305-316` + `FocusWeightAsync`): главный «вау»-момент экрана. Кандидат: fade-in + подсветка рамки, затухающая за базовую длительность.
4. **Ошибка ввода** (`Record.razor:138-141`, `.input-error`): появление без движения; кандидат — короткий shake (≤ 300 мс, один раз).
5. **«+ Подход» / степперы +/−** (`Record.razor:75-92`, `.btn-step:active` в `app.css:289-291`): тап-фидбэк уже есть цветом — добавить только сжатие при нажатии (`transform: scale(.97)`), если не конфликтует с 05.

Жёсткие ограничения (разведка 2026-12-15):

- `Record.razor:225` — `StateChanged += StateHasChanged` перерисовывает **весь** экран на каждый тик автосейва ⇒ анимации только mount-only (`@keyframes` на создании элемента), никаких `transition` на часто меняющихся классах и никаких анимаций на `.card-dark`/`main`.
- Подсказки упражнений (`Record.razor:106-131`) пересчитываются на **каждый** символ `oninput` ⇒ анимировать можно только появление контейнера `.suggest-list`, не `.suggest-item`.
- В /record анимировать **только** `transform`/`opacity`: `record-keyboard-spacer` (40vh) и `scrollIntoView({behavior:'smooth'})` при фокусе (`index.html:53-60`) дают layout-shift и конфликтуют с любыми height/margin-анимациями.
- Длительности — из токенов тикета 02, не свои миллисекунды.

## Критерии приёмки

- `dotnet build GymTracker.slnx` — 0 ошибок/0 предупреждений; `dotnet test src/GymTracker.Tests` — все зелёные (базовая линия 279 + новые, если логика тронута).
- Headless `/run-gymtracker`: `nav /record expect "Запись тренировки" click "+ Подход" shot record-set errors` — `errors` пуст; скриншот до/после.
- Проверено, что анимация **не** перезапускается на последующих перерисовках автосейва (визуально/по DOM: класс и `animation` не навешиваются повторно) — зафиксировать способ проверки в тикете.
- При `prefers-reduced-motion: reduce` (эмуляция в headless) ни одной анимации не проигрывается.
- В тикете — `## Answer`: что именно сделано, какие точки из списка отклонены и почему.

Источник: карта `.scratch/ui-polish/map.md`, разведка 2026-12-15 (агент motion).

## Answer

Закрыто 2026-12-15 (task/AFK). Все анимации — mount-only `@keyframes` из токенов тикета 02
(своих миллисекунд нет; пульс и flash — `calc()` от токенов), секция «Моушен: /record» в
`app.css` перед медиа-блоком reduced-motion.

**Сделано по точкам:**

1. **Индикатор автосохранения**: появление блока — `record-fade-down` (fade + slide-down);
   Pending/Saving — мягкая пульсация opacity (цикл `2×--motion-slow`, иначе 320 мс мерцает);
   Saved — одноразовый «pop» (scale 1.03) при входе в состояние, в следующем цикле
   проигрывается заново (класс снимался/ставился). **Отклонено**: отдельная анимация появления Error —
   блок к тому моменту уже смонтирован, появление покрыто fade-down, «без dramatism»
   соблюдается.
2. **Новый подход** (`.set-row`): slide-in + короткая вспышка подсветки — `::after` с фоном
   акцента, анимируется только его **opacity** (правило transform/opacity; фон карточки не
   перерисовывается). **`@key` не добавлен**: подходы добавляются в конец — Insert диффа даёт
   новый DOM-узел; у первого подхода узел может быть переиспользован под место «Подходов пока
   нет» (тот же `div`), но смена класса на `.set-row` всё равно стартует animation один раз —
   проверено headless (ниже). Стабильного id у `WorkoutSet` нет, вводить его ради анимации
   не стоит.
3. **Карточка упражнения**: класс `record-card` (`Record.razor`), fade-in при mount — новая
   карточка и загрузка сохранённой тренировки. **Отклонено**: «подсветка рамки» — анимация
   border/box-shadow это paint, правило тикета 02 разрешает только transform/opacity,
   glow-рамка стоила бы перерисовки каждого кадра на iOS.
4. **Ошибка ввода** (`.input-error`): shake 240 мс (`2×--motion-fast` ≤ 300 мс), 1 раз.
5. **Степперы +/− и «+ Подход»**: `transform: scale(.97)` на `:active` с transition
   `--motion-fast` к существующему цветовому фидбэку.

**Дополнительно** (по ограничениям тикета и хвосту тикета 02): контейнер `.suggest-list` —
fade при появлении (элементы подсказок не анимируются, список пересчитывается на oninput);
focusin-хелпер `index.html` — matchMedia-check `prefers-reduced-motion` вместо явного
`behavior:'smooth'` (сниппет research §3), комментарий у медиа-блока обновлён.

**Способ проверки «анимация не перезапускается на перерисовках»** (критерий приёмки):
временный харнесс `.scratch/record-motion/check.mjs` (Playwright, headless Edge) —
`getAnimations()` по `.set-row`: сразу после «+ Подход» = `[record-fade-down, record-flash]`,
после полной перерисовки дерева (oninput → StateHasChanged) = `[]` — анимации завершились и
**не** перезапустились. Reduced-motion: эмуляция `reducedMotion:'reduce'` — computed
`animation-duration` = 1e-05 s (медиа-блок гасит).

**Проверка**: `dotnet build GymTracker.slnx` — 0/0; `dotnet test src/GymTracker.Tests` —
279/279; драйвер `/run-gymtracker`: `nav /record … fill … click "+ Добавить упражнение"
click "+ Подход" shot record-set errors` — `console errors: нет`; скриншоты
`%TEMP%/gymtracker-shots/record-03-before.png`, `record-set.png`, `record-set-motion.png`
(после подхода с подставленным весом — анимации в момент клика).

Новых тикетов не всплыло; fog карты не изменилась.