# Map: GymTracker — моушен и логотип

Labels: wayfinder:map
Status: closed (2026-12-16) — все 9 тикетов resolved, фронтир пуст; карта архивируется как реестр решений effort'а.

## Destination

Приложение выглядит «живым» и own'ernым: в ключевых взаимодействиях /record, /history, /exercises и в самой обёртке (тап-бар, переключение темы) есть сдержанная анимация с уважением к `prefers-reduced-motion`, а у приложения свой логотип — заменён дефолтный «@»-глиф Blazor, разложенный по всем местам иконки (favicon, 192, 512, maskable, apple-touch-icon, манифест). Финиш — **реализованные и проверенные изменения**, не решения: владелец явно попросил сделать («Делай на свое усмотрение я потом приду проверю»), поэтому исполнение несёт сама карта; каждый тикет закрывается в своей сессии.

## Notes

- Domain: личный трекер силовых тренировок (контекст — карта `.scratch/gym-tracker-poc/map.md`, тикет 16 там про PWA-манифест, тикет 20 — про дубли). Effort чисто визуальный: данные, GitHub-логика и формулы подсказок **не трогаются**.
- Трекер: local-markdown (`.scratch/ui-polish/`).
- **Режим effort'а — исполнение, не планирование.** Отклонение от дефолта wayfinder'а («plan, don't do») разрешено владельцем 2026-12-15: «Отлично приложение работает все супер, но не хватает анимаций. И еще надо логотип придумать и поставить на иконку. Делай на свое усмотрение я потом приду проверю». Отсюда же: **grilling/HITL-дефолт для этой карты не применяется** — вкусовые решения (какой знак логотипа, какие длительности) принимает агент, владелец ревьюит постфактум. Если на ревью что-то не зайдёт — правка новым тикетом, а не спор в моменте.
- **Одна сессия — один тикет** (явное указание владельца: «в этой сессии карта или тикеты, каждый тикет в своей сессии»). Вследствие: research-тикеты **не** расстреливаются подпроцессами в сессии чартинга (дефолт wayfinder'а), а стоят на фронтире.
- Ограничения среды (наследуются из `.scratch/gh-pages-hosting/map.md`): gh CLI нет, токена GitHub у агентов нет, **агенту пушить запрещено** (креденшелы `grafsnikers` лежат в Git Credential Manager — запрет осознанный). Агент коммитит, пушит владелец.
- Проверка: `dotnet build GymTracker.slnx` — 0 ошибок/0 предупреждений; `dotnet test src/GymTracker.Tests` — базовая линия **279/279 зелёных** (~1 с, без сети); UI — скилл `/run-gymtracker` (`.claude/skills/run-gymtracker/driver.mjs`: headless Edge через Playwright, viewport 390×844, команды `nav/expect/click/fill/theme/shot/errors`, `errors` обязан быть пуст). Временные харнесс-проги — как раньше в `.scratch/<имя>/` (примеры: `loader-check/`, `suggest-14/`).
- Генерация PNG без сети: `python` (3.13.5, Pillow 12.3.0 + numpy) — **не** `python3` (store 3.14, Pillow нет); ImageMagick/rsvg/inkscape/cairosvg/sharp отсутствуют. Растрировать готовый SVG можно headless-браузером (Playwright, `channel: 'msedge'` — как `.scratch/loader-check/loader-check.mjs`).
- Хрупкие места, найденные на разведке 2026-12-15 (учитывать в тикетах 03–06):
  - `Record.razor:225` — `StateChanged += StateHasChanged` перерисовывает весь /record на каждый тик автосейва ⇒ анимации делать **mount-only** (`@keyframes`, срабатывает при создании элемента), а не `transition` на часто меняющихся классах.
  - `Record.razor:58-63` — `.set-row` рендерится без `@key`; Blazor диффит по позиции.
  - `Record.razor:106-131` — подсказки пересчитываются на **каждый** `oninput` ⇒ анимировать только появление контейнера списка, не элементы.
  - `app.css:124-127` + `index.html:53-60` — `record-keyboard-spacer` 40vh и `scrollIntoView({behavior:'smooth'})` при фокусе ⇒ в /record анимировать **только** `transform`/`opacity`, никаких height/margin.
  - `MainLayout.razor` — `.content` переиспользуется между страницами ⇒ переход-анимация на навигейшн без `Transition`-компонента не сработает (см. тикет 01).
  - `ThemeColorSyncTests.cs` — единственная сборка тестов, читающая файлы проекта: сверяет `--bg` из `app.css` с `index.html` и `manifest.webmanifest`. Меняем палитру — роняем тест (тикеты 07–08 палитру не трогают).
- Skills: research (тикет 01), prototype (не требуется — вкусовое решение принимает агент), `/run-gymtracker` (проверка UI в тикетах 03–09).

## Decisions so far

<!-- индекс: одна строка на закрытый тикет — гист + ссылка, детали живут в тикете -->

- [01 — research: межстраничные переходы и reduced-motion в Blazor WASM](issues/01-research-motion-api.md) (research, AFK, 2026-12-15): тикет 06 — **делать через View Transitions API** (iOS 18+, ~93%; фолбэк «мгновенная смена», JS-fade только запасной путь);mount-only анимации подтверждены диффом Blazor; `scrollIntoView smooth` CSS не гасится — нужен JS matchMedia-check; готовые сниппеты и ограничения метода — [research-motion-api.md](research-motion-api.md).
- [02 — task: моушен-фундамент — токены и prefers-reduced-motion](issues/02-motion-foundation.md) (task, AFK, 2026-12-15): токены `--motion-fast: 120ms` / `--motion-base: 200ms` / `--motion-slow: 320ms` / `--ease-out: cubic-bezier(0.2, 0.7, 0.3, 1)` в `:root` app.css (единые для тем) + медиа-блок `prefers-reduced-motion` в конце (приём «звёздочка + 0.01ms !important» принят рабочим); JS-скролл под медиа-блоком не гасится — matchMedia-check остаётся на тикет 03; правила раздела (transform/opacity, mount-only, без height/margin в /record) — комментарием у токенов; 279/279, headless-смоун /record тёмная/светлая — вёрстка идентична, errors нет.
- [03 — task: анимации /record](issues/03-record-motion.md) (task, AFK, 2026-12-15): все пять точек + контейнер подсказок и matchMedia-check JS-скролла (хвост 02) — mount-only `@keyframes` из токенов, только transform/opacity (вспышка строки — `::after` с opacity); `@key` у `.set-row` не введён (обоснование в тикете); анимации не перезапускаются на перерисовках автосейва — проверено `getAnimations()` харнессом `.scratch/record-motion/check.mjs`; reduced-motion гасит; 279/279, errors нет.
- [04 — task: анимации /history и /exercises](issues/04-history-exercises-motion.md) (task, AFK, 2026-12-15): детальная ветка — `.detail-enter` (record-fade-down); stagger списка — `list-fade-up` с инлайн-задержкой `calc(var(--motion-fast) * min(index, 5))`, потолок 600 мс, fill `backwards`; загрузка/пустота — `.fade-in` с `@key` (иначе переиспользование узла на loading→empty); reduced-motion получил `animation-delay: 0s !important`; тап-окно во время задержки принято как trade-off; 279/279, errors нет, харнесс `.scratch/history-motion/check.mjs`.

- [05 — task: микровзаимодействия обёртки — тап-бар, тема, кнопки](issues/05-chrome-motion.md) (task, AFK, 2026-12-15): тап-бар — `transition` на `color` + подъём активной иконки (sliding-индикатор отклонён, BLM-риск); тема — безопасная ветка (плавное выделение активной кнопки; глобальный transition фонов отклонён — paint + iOS-дёрганье); **единый источник правды scale(.97) — блок 03**, 05 расширил его `.suggest-item`; сообщения Настроек (ошибка/успех/ошибка списка репо) — существующий `.fade-in`, спиннер не сделан (layout-shift); 279/279, headless-флоу приёмки и смоун /record — errors нет.

- [06 — task: межстраничные переходы](issues/06-page-transitions.md) (task, AFK, 2026-12-15): сделано через View Transitions API — capture-клик по внутренним ссылкам + popstate оборачивают навигацию Blazor в `startViewTransition` (дефолтный кросс-фейд, длительность `--motion-slow`/`--ease-out` в CSS); фолбэки: нет API (iOS < 18) / reduced-motion — мгновенная смена; гонка — скип активного перехода (`skipTransition()` feature-detect со старым `skip()`); gate (Promise + MutationObserver childList) создаётся **до** `startViewTransition` — Chromium откладывает колбэк на следующий таск и Blazor успевает отрисоваться раньше (+14/+18 мс, debug.mjs); засада 2: в свежем Chromium `skip()` переименован в `skipTransition()`. Харнесс `.scratch/page-vt/check.mjs` — PASS (переход, фокус h1, гонка 1 skip/3 finished, reduced-motion, эмуляция iOS < 18, errors=0 во всех сценариях); build 0/0, 279/279; acceptance-флоу драйвера exit 0; workflow-верификация тремя линзами — находок нет. Программные `NavigateTo` из C# без перехода (осознанно).
- [08 — task: иконки PWA из логотипа](issues/08-pwa-icons.md) (task, AFK, 2026-12-15): PNG-набор из `icon.svg` — генератор `.scratch/ui-polish/icon-gen/gen.mjs` (headless Edge, Playwright): favicon 32 + icon-192 прозрачные (any), icon-512 (any), icon-maskable-512 + apple-touch-icon 180 с фоном #101418; манифест — три иконки (192 в apple-touch не дублируется — iOS берёт meta-линк); index.html: apple-touch-icon → новый 180, favicon — перезаписанная заглушка 32; заглушки перезаписаны на месте, палитра не тронута; maskable целиком в круговой маске (превью в out/); build 0/0, 279/279, live: 7 ассетов 200 + смоун /record errors пуст; **хвост тикета 16 карты POC (512/maskable) закрыт**.
- [07 — task: логотип — концепт и SVG-исходник](issues/07-logo-concept.md) (task, AFK, 2026-12-15): знак — **гиря** (монохромный силуэт: circle-корпус + дуга-ручка, stroke 44, round caps); `src/GymTracker/wwwroot/icon.svg`, цвет `#4f8ef7` (`--accent` dark; один акцент на обе темы), bbox центральные ~63% — maskable-маска не срезает; вариант «с фоном» — recipe с rect `#101418`. Превью 16/32/64/192 тёмная/светлая — `.scratch/ui-polish/logo/shots/` (харнесс `preview.mjs`): 32+ читается уверенно, 16 — силуэт с «ушком» ручки (типично для favicon). Штанга отклонена (горизонталь не заполняет квадрат), график-стрелка — читается как статистика; build 0/0, 279/279.
- [09 — task: финальная визуальная проверка и ревью](issues/09-visual-review.md) (task, AFK, 2026-12-16): все шесть пунктов зелёные, дефектов нет — смоун всех экранов и таб-бара (errors 0), фокус/центрирование на 360×800 и 390×844 (автофокус и scrollIntoView+spacer целы), reduced-motion гасит всё (0,01 мс, view-переходов нет), 10 подходов подряд без перезапуска анимаций на ререндере автосейва (max-латентность 447 мс), манифест/иконки валидны (200, sizes = PNG, maskable в круговой маске, favicon 32 различим), три review-линзы (CSS/домен/JS) — находок нет. Единственная правка: комментарий в index.html про `skipTransition` (ветка `skip()` — защитный фолбэк, на Chromium 159 метода нет). Артефакты — `.scratch/ui-polish/review/` (харнесс check.mjs, скриншоты, превью). Effort закрыт.

## Открытые тикеты

(нет — все тикеты 01–09 resolved; фронтир пуст)

Идеи в запасе (не в очереди, владелец вернётся позже):

- **Логотип в самом интерфейсе** (туман effort'а): сейчас знак живёт только в favicon/манифесте. Кандидаты — сплэш-лоадер (`index.html`, кольцо заменить/дополнить знаком) и, возможно, пустые состояния. Гиря читается в 32+ px, на 16 px — силуэт с «ушком» ручки; конфликт с эмодзи-иконками таб-бара не подтвердился (знак туда не ставится).
- **Скелетоны загрузки**: «Загружаю тренировки…» на /record, /history, /exercises — статичный текст. Отдельная работа по форме (skeleton-карточки), не «анимация одного элемента»; заводить, когда станет ясно, не даёт ли она layout-shift при приходе реальных данных.
- **Анимация самого сплэш-лоадера**: Blazor подменяет содержимое `#app` при старте, fade-out сплэша средствами Blazor не сделать — нужен JS-хук в `index.html`. Кандидат на тикет вместе с логотипом в сплэше.

Порядок: 02 — корень (разблокирует 03–06), закрыт 2026-12-15; 07 — независимая ветка (логотип), 08 и 09 — хвост. 01 закрыт (research); 03, 04, 05, 06, 07, 08 закрыты 2026-12-15; 09 закрыт 2026-12-16. Фронтир пуст.

## Not yet specified

(пусто — effort завершён; кандидаты перенесены в «Идеи в запасе»)

## Out of scope

- Изменение палитры тем (`--bg`, `--accent` в `app.css`) под логотип: палитра зафиксирована тестом `ThemeColorSyncTests`, effort визуальный, не реbranding. Если знак потребует другого фона — это новый effort.
- Service Worker, пуш-установка, офлайн-режим: тикет 16 карты POC оставил манифест без SW осознанно; иконки — не про это.
- Графики, статистика, программы тренировок: за пределами обеих предыдущих карт (см. `../gym-tracker-poc/map.md`, «Out of scope»).
- Переделка эмодзи-иконок таб-бара на SVG-набор: визуальный effort про моушен и иконку приложения, не про иконографию навигации. Вернуться — отдельный effort.
- Любые правки данных, GitHub-клиента, автосейва и формулы подсказок: effort не касается доменной логики.