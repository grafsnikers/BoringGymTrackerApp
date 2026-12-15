# Task: микровзаимодействия обёртки — тап-бар, переключение темы, кнопки

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: 02-motion-foundation.md
AFK: да

## Question

**Обёртка приложения (навигация, настройки, кнопки) реагирует на тап только цветом. Добавить отклик, который не мешает вводу.**

Точки:

1. **Тап-бар** (`Layout/NavMenu.razor:4-21`, `.tabbar-item` / `.active` в `app.css:144-164`): смена активной вкладки — мгновенная смена цвета. Кандидаты: `transition` на `color` + лёгкий подъём/увеличение иконки у активной; **не** делать sliding-индикатор между вкладками (BLM-риск: `NavMenu` перерисовывается по `LocationChanged`, позиция считается из DOM).
2. **Переключение темы** (`Pages/Settings.razor:15-22`, `.theme-option.active` в `app.css:381-396`): смена темы сейчас — мгновенная подмена CSS-переменных. Кандидат: короткий `transition` на фоновых цветах (`background-color`/`color`) с оговоркой — на iOS переход по переменным может дёргаться; если дёргается, ограничиться плавным выделением активной кнопки. Сам `applyTheme` (`index.html:31-37`) не трогать: он работает до загрузки Blazor и синхронизирует `meta[color-scheme]`.
3. **Кнопки**: `.btn-step` и `.suggest-item` уже имеют `:active`-цвет (`app.css:289-291`, `:319-321`); добавить сжатие `transform: scale(.97)` — **согласовать с тикетом 03**, чтобы не анимировать одно и то же дважды (договориться, чей это CSS-блок).
4. **«Проверить и сохранить» в Настройках** (`Settings.razor:101-113`): текст меняется на «Проверяю...» без движения, ошибка/успех появляются молча. Кандидат: появление сообщения — fade; спиннер — только если это не layout-shift (кнопка меняет ширину ⇒ не делать).

Ограничения: `transform`/`opacity`/`color`, токены 02, `prefers-reduced-motion` уважается медиа-блоком 02.

## Критерии приёмки

- `dotnet build GymTracker.slnx` — 0/0; `dotnet test src/GymTracker.Tests` — все зелёные.
- Headless `/run-gymtracker`: `nav /settings expect "GitHub-токен" click "Светлая" theme shot settings-light errors` — `theme: data-theme=light`, `errors` пуст (регрессия переключателя темы исключена).
- В тикете зафиксировано, где живёт CSS тап-фидбэка кнопок (03 или 05), чтобы не было двух источников правды.

Источник: карта `.scratch/ui-polish/map.md`, разведка 2026-12-15.

## Answer

task/AFK, 2026-12-15. Все четыре точки закрыты, CSS-only ( Razor — только классы сообщений):

1. **Тап-бар**: `transition: color` у `.tabbar-item` + подъём активной иконки
   (`transition: transform` у `.icon`, `.tabbar-item.active .icon { transform: translateY(-2px) }`).
   Sliding-индикатор не сделан (BLM-риск из тикета подтверждён: `NavMenu` перерисовывается по
   `LocationChanged`).
2. **Тема**: выбрана безопасная ветка тикета — плавное выделение активной кнопки
   (`transition` на `color`/`border-color` у `.theme-option`). Глобальный transition фонов
   **отклонён**: background-color — paint (против правила раздела токенов 02 «только
   transform/opacity/color»), плюс риск дёрганья на iOS при подмене переменных. `applyTheme`
   в `index.html` не тронут.
3. **Кнопки — где живёт CSS тап-фидбэка (критерий приёмки)**: **единый источник правды — блок
   тикета 03** в `app.css` («Моушен: /record»); `.btn-step`/`.set-add` уже получили `scale(.97)`
   там. Тикет 05 **не создавал своего блока**, а расширил блок 03 одним селектором `.suggest-item`
   (+ комментарий о владельце блока в самом CSS). Двух источников правды нет.
4. **«Проверить и сохранить»**: сообщение ошибки, успеха и ошибка списка репозиториев получили
   существующий класс `.fade-in` (тикет 04; mount-only — узел вставляется диффом Blazor при
   появлении). Спиннер не сделан (менял бы ширину кнопки = layout-shift, как и predicted в тикете).

Ограничения соблюдены: только transform/opacity/color, длительности — токены 02,
`prefers-reduced-motion` гасит всё медиа-блоком 02. Палитра не тронута — `ThemeColorSyncTests`
зелёный.

Проверка: `dotnet build GymTracker.slnx` — 0/0; `dotnet test src/GymTracker.Tests` — 279/279;
headless-флоу приёмки: `nav /settings expect "GitHub-токен" click "Светлая" theme shot
settings-light errors` → `theme: data-theme=light localStorage=light`, `console errors: нет`;
 additional-смоун `/record` (активная вкладка с подъёмом иконки, карточки на месте) — errors нет.
Скриншоты: `settings-light.png`, `record-t05.png` (`%TEMP%/gymtracker-shots/`).