# Факты про подпуть `/BoringGymTrackerApp/` для тикета 02

Аудит 2026-12-15 (workflow `gh-pages-subpath-audit`, 13 агентов: два прохода «код» и «черновик workflow», адверсарная верификация blocker-находок, критик полноты). Вход — решение владельца из [тикета 03](issues/03-task-create-pages-repo.md): сайт является **project page**, то есть живёт по адресу `https://grafsnikers.github.io/BoringGymTrackerApp/`.

**Пробел закрыт:** третий проход («первичные доки GitHub Pages и Blazor про подпуть») упал с терминальной ошибкой API, повтор (`subpath-docs-retry`, 5 агентов + критик, 2026-12-15) — секция «Первичные доки» в конце файла. Факты про доки ниже помечены как пришедшие из других проходов, а не из целевого прогона, и сверены с секцией.

Метод прохода «код»: grep по `src/` + чтение найденного целиком + **эмпирическая проверка** вне репозитория (копия `src/GymTracker` в `%TEMP%`, `dotnet publish -c Release` на SDK 11.0.101, локальный сервер, эмулирующий Pages: сайт в `/BoringGymTrackerApp/`, всё остальное — 404, неизвестный путь внутри подпути — `404.html` со статусом 404, headless Edge через playwright из `.claude/skills/run-gymtracker/node_modules`). Прогнаны три варианта: V1 «как есть», V2 «только base href», V3 «base href + относительные ссылки». Временные каталоги удалены, репозиторий не изменялся.

## Главный вывод

**Одним `<base href>` вопрос не закрывается.** Блокеров три, и все три подтверждены адверсарной проверкой:

1. `<base href="/">` в артефакте деплоя → ассеты 404 (белый экран).
2. Семь навигационных URI в `.razor` абсолютные от корня домена → приложение убегает с подпути при первом же редиректе и на первом же табе.
3. `start_url`/`scope` в манифесте = `/` → PWA-ярлык и область действия указывают на корень origin.

Порядок шагов в workflow при этом жёстко вытекает из механики: **publish → rewrite base href в `publish/wwwroot/index.html` → `cp index.html 404.html` → upload-pages-artifact**. Если скопировать `404.html` раньше, deep link получит `<base href="/">` и даст белый экран с 404 на всех ассетах — при том что навигация внутри SPA будет работать, и баг выглядит «плавающим».

## Доказательство пункта 2 (почему роутеру нужна отдельная обработка)

Из кода рантайма `microsoft.aspnetcore.components.webassembly` 11.0.1 (`_framework/blazor.webassembly.js`):

- `function Re(e){…Ae.href=e,Ae.href}` — href резолвится через anchor от `document.baseURI`;
- `function Ie(e){const t=(n=document.baseURI).substring(0,n.lastIndexOf("/")); … return e.startsWith(t)&&(""===r||"/"===r||"?"===r||"#"===r)}` — Blazor перехватывает клик **только** если абсолютный URL начинается с каталога base URI;
- обработчик клика: `const n=Re(t.getAttribute("href"));Ie(n)&&(e.preventDefault(),Qe(n,!0,!1))` — если `Ie` вернул false, `preventDefault` не вызывается, браузер делает полный переход;
- `function Ze(e,t,n=!1){const r=Re(e),o=at();if(t.forceLoad||!Ie(r)||…)…location.href=e…}` — то же для `NavigationManager.NavigateTo`;
- `getBaseURI:()=>document.baseURI` — базовый URI роутера = содержимое `<base href>`.

Юнит-проба `Microsoft.AspNetCore.Components` 11.0.1 на SDK 11.0.101 (BaseUri = `https://grafsnikers.github.io/BoringGymTrackerApp/`):

| вызов | результат |
|---|---|
| `ToAbsoluteUri("/record")` | `https://grafsnikers.github.io/record` — **корень origin, base href игнорируется** |
| `ToAbsoluteUri("record")` | `https://grafsnikers.github.io/BoringGymTrackerApp/record` |

Ведущий слэш = корень origin. Отсюда эмпирика: **V2** (исправлен только base href) — загрузка `/BoringGymTrackerApp/` сразу уводит на `http://127.0.0.1:8099/record` → 404, клик «История» → `/history` → 404; при этом deep link `/BoringGymTrackerApp/settings` рендерится нормально (сам роутер подпуть переваривает). **V3** (base href + относительные ссылки) — редирект даёт `/BoringGymTrackerApp/record`, CSS применился (`body` bg `rgb(16,20,24)`), все четыре таба кликаются внутри подпути, класс `active` ставится верно, deep link работает.

Правило совпадает с официальным документом Microsoft `learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/app-base-path.md` (получен 2026-12-15): «Incorrect: `<a href="/account">` / Correct: `<a href="account">`», «Incorrect: `Navigation.NavigateTo("/other")` / Correct: `Navigation.NavigateTo("other")`», «Incorrect: `GetFromJsonAsync("/api/Account")` / Correct: `GetFromJsonAsync("api/Account")`». Третье правило в проекте уже соблюдено (`Pages/Settings.razor:221`).

## Обязательные правки

| Файл:строка | Сейчас | Надо | Статус |
|---|---|---|---|
| `src/GymTracker/Pages/Index.razor:8` | `Navigation.NavigateTo("/record", replace: true);` | `NavigateTo("record", replace: true)` | blocker, подтверждено (V3) |
| `src/GymTracker/Layout/NavMenu.razor:5,9,13,17` | `href="/record"`, `"/history"`, `"/exercises"`, `"/settings"` | `href="record"` и т.д. без ведущего слэша | blocker, подтверждено (V3) |
| `src/GymTracker/Shared/LoadFailureCard.razor:13` | `href="/settings"` | `href="settings"` | blocker, подтверждено (карточка рендерится из `History.razor:14`, `Exercises.razor:14`, `Record.razor:36` при `GithubNotConfiguredException`) |
| `src/GymTracker/Pages/NotFound.razor:6` | `<a href="/">На главную</a>` | `<a href=".">` (или `"./"`) | warning, подтверждено |
| `src/GymTracker/wwwroot/index.html:22` | `<base href="/" />` | `/BoringGymTrackerApp/` — **но способ (в репозитории vs в CI-шаге) не решён** | blocker, см. открытые решения |
| `src/GymTracker/wwwroot/manifest.webmanifest:4-5` | `"start_url": "/"`, `"scope": "/"` | `"./"` **или** `"/BoringGymTrackerApp/"` — проходы разошлись, см. открытые решения | blocker |

## Что НЕ нужно трогать (инвентаризация «чистых» мест)

Проверено чтением и прогоном V3:

- относительные `href` ассетов в `index.html` (`lib/bootstrap/…` стр. 24, `css/app.css` стр. 25, `manifest.webmanifest` стр. 16, `_framework/blazor.webassembly#[.{fingerprint}].js` стр. 119) — резолвятся от `<base href>`, в V3 все вернули 200;
- `href="."` в index.html (лоадер/тема) — корректен в обоих Deployment-вариантах;
- `NavigationManager.NavigateTo` больше нет нигде, кроме `Index.razor:8` (grep по `src`);
- `GetFromJsonAsync`/`HttpClient` — пути относительные, правило app-base-path.md уже соблюдено;
- `app.css` — `url(...)` не абсолютные;
- `GitHubClient` и логика данных — к хостингу не относятся (out of scope карты).

## Дельты черновика workflow (`research-pages-dotnet11.md`)

Черновик — вход тикета 02, и он **contaminated**: Built под корневой URL, отменённый решением тикета 03. Копировать из него без правок нельзя.

| Строки | Что там | Что не так |
|---|---|---|
| 41, 161 | «без base-href rewrite (корень origin)», «rewrite base href нам не нужен» | **отменено** — rewrite обязателен; подтверждено адверсарно |
| 61–70 | раздел про `404.html` | сформулирован под корень |
| 87–95 | раздел 6 «PWA с корня» + манифест | `start_url`/`scope` под корень |
| 109 | `branches: [<DEFAULT_BRANCH>]` | → `branches: [master]` (решение тикета 03) |
| 141–142 | шаг `cp index.html 404.html` стоит **до** любых правок HTML | нужен после rewrite base href |
| 77, 159 | оговорка «если фактическая раскладка .NET 11 иная» | закрыта локальным publish: `dotnet publish src/GymTracker -c Release -o publish`, артефакт `publish/wwwroot`; **publish solution'а не годится** — `NETSDK1194` + `GymTracker.Tests` в одном каталоге |
| 162 | HITL-пункт «создать репо, включить Pages» | устарел: репо существует, Pages включён (`has_pages: true`); остались только Source/permissions, и то со слов владельца |
| 163 | чек-лист «проверить на живом сайте» под корень + `blazor.boot.json` | URL надо префиксовать подпутём; `blazor.boot.json` .NET 11 не генерирует |
| — | `on.push.paths` отсутствует | открытый выбор тикета 02 |
| — | `.nojekyll` «не нужен» | расходится с доками .NET; доки GitHub и эмпирика (blazor-samples) за «не нужен», пустой файл — дешёвая страховка; см. противоречия |

Что подтвердилось без изменений: версии `upload-pages-artifact@v5` / `deploy-pages@v5` и permissions `pages: write, id-token: write` актуальны; официальный пример `dotnet/blazor-samples` пинит actions по SHA; ожидаемый размер артефакта ~30 МБ, 194 сжатых дубликата в `_framework/`/`lib/` — нормальное следствие (trimming не менять, `wasm-tools` на runner не проверен).

## Открытые решения — повестка grilling'а тикета 02

Критик полноты: «`map.md:7` заявляет “все решения приняты”, а в дайджесте 8–9 открытых решений владельца». Ниже — они же и есть то, что должен закрыть grilling. Рекомендации — от агентов, не решения владельца.

1. **Где живёт base href**: sed в workflow между publish и `cp 404.html` (рекомендация: ноль зависимостей, `dotnet run` не затрагивается) / сторонний action `SteveSandersonMS/ghaction-rewrite-base-href` + allowlist в настройках репо / хардкод в исходнике + `--pathbase`/`launchSettings` (проверено: флаг `--pathbase` парсится, но static-web-assets под ним не отдаёт `css/` (404), контрольный прогон без флага — 200; на реальном GymTracker под флагом не прогонялся; поведение publish под флагом не проверялось).
2. **`start_url`/`scope` в манифесте**: `"./"` (рекомендация код-прохода: работает и в корне, и в подпути, и при смене имени репо) / `"/BoringGymTrackerApp/"` в исходнике (рекомендация draft-прохода) / то же через CI-шаг. Проходы дают взаимоисключающие правки одного файла.
3. **Форма исправления 7 навигационных URI**: относительные (`record`, `.` — рекомендация, совпадает с app-base-path.md, не создаёт завязки на URL) / абсолютные подпути (`/BoringGymTrackerApp/record` — сломает `dotnet run` с корня). Если относительные — записать правило в карту/CLAUDE.md, чтобы новые страницы не возвращали `href="/…"`.
4. **Deep links**: ратифицировать «копия `index.html` → `404.html`» уже в условиях подпути (решение раунда 2 Q2=а принято **до** решения про подпуть) / пересмотреть на `rafrex/spa-github-pages` с `segmentCount = 1`. Оговорка: копия даёт deep link со статусом 404 (на rendering не влияет, service worker'а нет) и несовместима с будущим SW.
5. **Триггер**: без `paths` (рекомендация для POC: меньше тихих отказов) / `paths: [src/GymTracker/**, GymTracker.slnx, .github/workflows/pages.yml]` (иначе push правок `.scratch/` пересобирают ~30 МБ; наивный фильтр без workflow-файла в списке — самый тихий способ не задеплоить).
6. **Пиннинг actions**: по SHA (как официальный `static.yml` — практика репо, не требование GitHub) / по мажорным тегам (доки GitHub: для экшенов org `actions/` тег допустим — «Pin actions to a tag only if you trust the creator»). На первый деплой не влияет, но спецификация должна содержать один вариант.
7. **`.nojekyll`**: без него + проверка `_framework/dotnet.*.js → 200` в чек-листе первого прогона / пустой `.nojekyll` в артефакт как дешёвая страховка.
8. **Состав публичного репо**: чистить `.claude/` (337 файлов, включая `launch.json` и скилл `run-gymtracker`) и `.agents/` (332, дубль) до первого публичного деплоя / оставить (рекомендация для POC). На хостинг не влияет, но это единственное висящее решение топологии.
9. **Модель исполнения**: агент коммитит локально, пушит только владелец (следствие запрета из тикета 03) / агент готовит патч, владелец применяет и пушит. Пункт 2 Question тикета 02 («push локальной истории: remote добавить, ветка») устарел — история уже в репо.

**Маскируется под решения, но решениями не является** (критик): `branches: [master]` (уже принято, тикет 03) · порядок «publish → rewrite → cp 404.html → upload» (вытекает из механики) · префиксование URL в чек-листе и удаление `blazor.boot.json` (factual correction) · «что делать с уже запушенной историей» (закрыто: секретов нет, тикет 03) · HITL-пункт про создание репо (уже выполнено владельцем).

## Непроверенные факты — риски первого деплоя

Ни один из них нельзя проверить до первого прогона workflow; каждый должен иметь пункт в чек-листе верификации.

- **Source = GitHub Actions и Workflow permissions = Read and write**: подтверждены только со слов владельца; анонимный API их не отдаёт (`/pages`, `/actions/permissions` требуют аутентификации). Если permissions окажутся «Read», первый же `deploy-pages` упадёт с 403 «Resource not accessible by integration».
- **404.html для project page**: подтверждено эмпирически на project page (`mmistakes.github.io/minimal-mistakes`): несуществующий путь → статус 404, тело = `/<repo>/404.html`, поиск внутри подпути. Доки про статус-код и корень поиска для подпути молчат. Остаточный риск: эмпирика на branch-source (Jekyll), artifact-деплой и наш сайт не проверены — пункт чек-листа оставить.
- **`_framework/` без `.nojekyll`**: эмпирически подтверждено (`blazor-samples`: `.nojekyll` в артефакте нет, `_framework/*.js` → 200); расхождение с доками .NET зафиксировано, их утверждение о пропуске подчёркивания опровергается их же примером. Чек-лист `_framework/dotnet.*.js → 200` оставить.
- **URL без завершающего слэша**: 301 на слэш или 404 — от этого зависит работоспособность ссылок без слэша; сейчас сайт целиком 404-ит, проверить нечего.
- **Регистр и написание сегмента** на живом Pages — взяты из тикета 03, не проверены.
- **`dotnet run --pathbase=/BoringGymTrackerApp`** на SDK 11.0.101: флаг парсится (`WasmAppHost --pathbase=…` подтверждён), но dev-сервер под ним не отдаёт `/BoringGymTrackerApp/css/app.css` (404), тогда как без флага `/css/app.css` → 200; publish не затронут; версия SDK с `--pathbase` не установлена. Критично только если выбран хардкод base href в исходнике.
- **Сед-паттерн** `s|<base href="/" />|…|` должен совпасть с опубликованным `index.html` дословно; спецификация должна содержать post-check (grep base href в артефакте до upload).
- **`wasm-tools` на `ubuntu-latest`**: в readme runner-образов не упомянут — ожидаемый размер артефакта может не совпасть.
- **Провижининг Pages после успешного workflow**: первый прогон может отдать 404 ещё несколько минут — иначе ложный провал верификации.
- **iOS Safari при `start_url: "./"` в подпути**: документ Apple не найден (404), на правку не влияет.
- **Локальный `dotnet run` после перехода на относительные href**: прогон именно `localhost:5264` с новой razor-разметкой не приложен — дешёвая приёмка перед пушем.

## Противоречия, которые тикет 02 обязан разрешить

1. **Манифест**: код-проход → `"./"`, draft-проход → `"/BoringGymTrackerApp/"`. Взаимоисключающие правки одного файла.
2. **`NotFound.razor:6`**: код-проход → `href="."`, draft-проход → `href="./"`. Функционально эквивалентно, но спецификация не должна содержать две строки.
3. **Состояние настроек репо**: draft-проход подаёт Source/permissions как невыполненное действие владельца, тогда как тикет 03 и карта фиксируют `has_pages: true` и подтверждение владельца. HITL-чеклист спецификации не должен отправлять владельца повторять сделанное.
4. **Destination карты**: «все решения по хостингу приняты… сессия-исполнение может реализовать хостинг, ничего не решая заново» против 8–9 открытых решений выше.
5. **`.nojekyll`**: research §3 («artifact-деплой не гоняет Jekyll») против доков .NET («deploy-pages skips folders starting with underscore… add `.nojekyll`»). Разрешён эмпирически 2026-12-15: artifact-деплой blazor-samples без `.nojekyll` в артефакте отдаёт `_framework/*.js` → 200; доки GitHub про artifact-деплой Jekyll не упоминают. Открыт хвост: почему доки .NET так пишут — medium.
6. **Question тикета 02, пункты 2 и 3**: «push локальной истории (remote добавить)» и «fallback: publish локально» устарели — история запушена владельцем 2026-12-15 09:56, SDK 11 на runner подтверждён тикетом 01.
7. **`research-pages-dotnet11.md` §4**: пример deep link `/workouts/5` — таких роутов в приложении нет (`/record`, `/history`, `/exercises`, `/settings`, `/not-found`).

## Первичные доки (секция прогона `subpath-docs-retry`, 2026-12-15)

Пять вопросов, закрытые первоисточниками (docs.github.com, learn.microsoft.com, web.dev/MDN) и эмпирикой; критик полноты — правки внесены выше по тексту. Факты, на которые опирается спецификация:

1. **404.html на project page**: GitHub ищет файл в корне деплоя проекта (то есть в `/BoringGymTrackerApp/404.html`, не в `/404.html` origin) и отдаёт со статусом 404; эмпирика — `mmistakes.github.io/minimal-mistakes`. Доки ([custom 404 page](https://docs.github.com/en/pages/getting-started-with-github-pages/creating-a-github-pages-site)) механику подтверждают, но про подпуть и статус-код молчат.
2. **.nojekyll для artifact-деплоя**: доки GitHub привязывают Jekyll/.nojekyll к branch-source; artifact-деплой (`upload-pages-artifact` + `deploy-pages`) Jekyll не упоминает. Доки .NET противоречат, но их пример `dotnet.github.io/blazor-samples` (artifact, `.nojekyll` в артефакте нет) отдаёт `_framework/*.js` → 200 — опровергает их же утверждение. Вывод: без `.nojekyll` + чек-лист `_framework/*.js → 200`; пустой файл — допустимая страховка.
3. **Пиннинг actions**: `@v5` — latest major для обоих экшенов (проверено API 2026-12-15: `upload-pages-artifact` v5.0.0, `deploy-pages` v5.0.1). Доки GitHub: «Pin actions to a tag only if you trust the creator» — для экшенов org `actions/` тег легитимен. SHA-пиннинг `static.yml` — практика репо, не требование. (Критик предположил latest major = v6; перепроверено: v6 нет, только v5.)
4. **PWA в подпути**: service worker для установки не требуется (web.dev 2024, MDN); относительный `start_url`/`scope` резолвится от URL манифеста (W3C), `"./"` поддержан MDN («default behavior on all browsers») и шаблоном `dotnet/aspnetcore`. Реальный блокер установки в проекте — нет 512px-иконки.
5. **base href / `--pathbase`**: доки Microsoft дают только «правка в исходнике» (`<base href="/CoolApp/">`, trailing slash обязателен) плюс вариант `<base>` через `App.razor` HeadContent; CI-sed/сторонние action доки не рекомендуют. `--pathbase` на SDK 11.0.101 парсится, но dev-сервер под ним не отдаёт `css/` (404) — то есть вариант «хардкод + `--pathbase`» ломает локальный запуск, что подтверждает выбор sed в workflow (решение Q1 раунда 1).

## Чек-лист верификации первого деплоя (минимум из аудита)

Без токена, по публичному URL:

1. `https://grafsnikers.github.io/BoringGymTrackerApp/` → 200, console без ошибок;
2. `.../BoringGymTrackerApp/_framework/dotnet.*.js` → 200 (страховка от `.nojekyll`-риска);
3. `.../BoringGymTrackerApp/manifest.webmanifest` и иконки → 200;
4. deep link `.../BoringGymTrackerApp/settings` (перезагрузка страницы) рендерит «Настройки»;
5. клик по каждому из четырёх табов остаётся **внутри** `/BoringGymTrackerApp/` (URL не уезжает на корень origin);
6. «На главную» из `NotFound` приводит к `/BoringGymTrackerApp/`;
7. `https://grafsnikers.github.io/` (корень origin) — ожидаемый 404;
8. повторять не раньше, чем через несколько минут после успешного прогона workflow (провижининг Pages).