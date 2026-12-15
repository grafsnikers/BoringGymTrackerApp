# Устаревшая документация и комментарии: README, ExerciseCatalog, терминология

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Задача: закрыть подтверждённые stale-doc/terminology-пункты (находки S8, S9, P2, P8 ревью 2026-12-14). Только механика — текст/комментарии, решений владельца не требуется.**

### 1. README устарел: «каркас, страницы-заглушки» (S9)

`src/GymTracker/README.md:28` — «Сейчас это каркас: страницы-заглушки». Неверно: GitHubClient (тикет 02), /record (03), /history+/exercises (04), тема (05) реализованы. **Правка:** переписать README под текущее состояние — что есть (страницы, автосейв, снапшоты, каталог/подсказки), как запустить. Тикет 01 требовал зафиксировать запуск в README.

### 2. README противоречит CLAUDE.md по запуску (P2)

`src/GymTracker/README.md:13-18` требует `https://IP:5265` (secure context, самоподписанный сертификат), тогда как тикет 01 (`issues/01-scaffold-blazor-wasm.md:23`) и CLAUDE.md: «`dotnet run` → http://localhost:5264; с телефона — по IP в LAN». `src/GymTracker/Properties/launchSettings.json:8` слушает оба порта. **Правка:** согласовать — README должен соответствовать решению владельца (POC без хостинга, http в LAN). Если 5265/https где-то нужен (secure context для Service Worker/PWA — см. тикет 16) — не противоречить, а явно объяснить в README; иначе убрать. **Не менять** launchSettings без согласования с тикетом 16 (PWA).

### 3. Устаревший doc-комментарий ExerciseCatalog (P8)

`src/GymTracker/Services/ExerciseCatalog.cs:11-12` — «EnglishName — справочное, в подсказках не участвует до решения тикета 14». Устарело: `src/GymTracker/Services/ExerciseNameSuggest.cs:210-211` (`TextFields`) включает `entry.EnglishName` в текстовые поля (решение тикета 14 п.2, тикет 15). **Правка:** обновить комментарий — EnglishName участвует в скоринге как текстовое поле.

### 4. Терминология vs GLOSSARY (S8)

`src/GymTracker/Services/ExerciseNameSuggest.cs:320` — doc-комментарий «ветка дедупликации» в `Trigrams`. GLOSSARY.md:46 для Слияния даёт `_Avoid_: дедупликация` (предпочтительно «слияние/merge»); там же в коде/комментариях встречается «fallback» вместо «сирота» (GLOSSARY :275 и :47 — сирота = имя без пары в каталоге). **Правка:** в doc-комментариях и идентификаторах использовать терминологию GLOSSARY («слияние», «сирота»); публичные имена трогать только если переименование не ломает API/тесты — иначе только комментарии.

### 5. Опечатка в GithubExceptions (P8, хвост)

`src/GymTracker/Services/GithubExceptions.cs:59` (или ~685 по первоначальной находке — уточнить grep'ом «sha persist») — опечатка «sha persist». **Правка:** исправить текст сообщения/комментария.

### Критерии приёмки

- `dotnet build src/GymTracker` — 0 ошибок, 0 warnings.
- `dotnet test` — все зелёные (комментарии/текст не ломают).
- README: соответствует текущему состоянию и решению владельца по запуску; противоречия с CLAUDE.md нет.
- ExerciseCatalog.cs и ExerciseNameSuggest.cs: комментарии не противоречат коду и GLOSSARY.
- map.md: результат — запись в «Decisions so far» (если P2 потребовал явного решения по 5265 — зафиксировать), запись в «Открытые тикеты» очищена.

Источник: ревью 2026-12-14 (находки S8, S9, P2, P8)

## Answer

Закрыто 2026-12-15 (task/AFK, build 0/0, 279/279 тестов зелёных).

1. **README переписан** (S9): структура описывает текущее состояние — /record с автосейвом и
   подсказками, /history и /exercises через снапшоты, /settings (PAT, репо-пикер, owner из
   токена, проверка репо), GitHubClient, ExerciseCatalog, тема; «каркас/заглушки» убраны.
2. **Запуск согласован с CLAUDE.md** (P2): README — http://localhost:5264 и http://<IP>:5264
   с телефона (решение владельца). Проверка: Service Worker в приложении **нет** (grep
   `serviceWorker|registerServiceWorker` — пусто, в index.html только `<link rel="manifest">`),
   `crypto.subtle` не используется нигде (единственное упоминание было в самом README) —
   утверждение «по http с телефона Blazor не стартует» непроверяемо и противоречит записи
   владельца; https://…:5265 в README оставлен одной строкой как **задел** (secure context
   понадобится будущему PWA с SW), launchSettings **не менялся** (требование тикета).
3. **ExerciseCatalog.cs** (P8): комментарий про EnglishName — теперь «текстовое поле скоринга
   наравне с Name и синонимами (тикет 14, реализация 15)» — соответствует `TextFields`.
4. **Терминология** (S8): `ExerciseNameSuggest.cs` «ветка дедупликации» → «ветка EXACT»
   (GLOSSARY _Avoid_: дедупликация). Пункт про «fallback вместо сирота» **не подтвердился**:
   GLOSSARY сейчас 52 строки (ссылки :275/:47 устарели), термина «fallback» там нет; код уже
   последовательно говорит «сирота» — правок не потребовалось. «fallback» в других файлах
   (RepoPicker, GitHubClient, WorkoutFileName) — про другие вещи (ручной ввод, чтение по
   файлам, slug), не терминология GLOSSARY.
5. **GithubExceptions.cs:76** (P8): «конфликт sha persist» → «sha-конфликт сохраняется
   после исчерпания повторов».

Новых тикетов не всплыло; фронтир пуст.