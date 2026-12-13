# Map: GymTracker POC

Labels: wayfinder:map

## Destination

Работающее POC-приложение GymTracker: Blazor WebAssembly (.NET 11), mobile-first, открывается локально (`dotnet run` / статический сервер, на телефоне — по IP в той же сети). Запись тренировки с автосохранением каждого подхода и просмотр истории (список тренировок + история по упражнению). Данные — JSON-файлы в приватном GitHub-репо через API, сервера нет.

## Notes

- Domain: личный трекер силовых тренировок (жим лежа и т.п.). Модель POC: Workout { date, exercises: [{ name, sets: [{ weight, reps }] }] }.
- Трекер: local-markdown (`.scratch/gym-tracker-poc/`).
- Принятые ограничения (решения владельца):
  - Хостинг не в POC: исходники и данные в одном **приватном** репо; POC запускается локально. gh-pages и публичный репо под код — следующий этап, за пределами карты.
  - Аутентификация в GitHub: fine-grained PAT, вводится один раз на экране настроек, хранится в localStorage. (Никаких hardcoded токенов.)
  - Framework: .NET 11 SDK (на машине: 8.0.428, 9.0.124/321, 11.0.101).
  - Запись: автосохранение каждого подхода. «Полноценный git commit/push» из браузера **отменён владельцем 2026-12-13** (github.com не отдаёт CORS на git smart-HTTP endpoints — см. research-github-as-db.md): сохранение = **API-коммит** — Contents API PUT на каждый автосохранение (каждый PUT создаёт настоящий commit-объект в истории репо); Git Data API (createBlob/createTree/createCommit/updateRef) — запасной путь, если понадобится multi-file commit.
  - Хранилище: один JSON-файл на тренировку (`data/<date>-<slug>.json` через тот же Contents API PUT).
  - История по упражнению: выбор из списка упражнений, посчитанного из сохранённых тренировок.
- gh CLI не установлен; dotnet SDK есть.
- Skills: research (для fact-finding), grilling/domain-modeling при неясностях.

## Decisions so far

- [Исследование: GitHub как БД из браузера](research-github-as-db.md): isomorphic-git отклонён (нет CORS на git-endpoints github.com, нужен прокси); выбран fine-grained PAT + REST API (Contents PUT на каждый автосейв; Git Data API — если понадобится полноценный multi-file commit); CORS у api.github.com подтверждён; OAuth device flow из WASM не работает — только PAT в localStorage.
- [Scaffold: Blazor WASM проект GymTracker](issues/01-scaffold-blazor-wasm.md): проект `src/GymTracker` (.NET 11) создан и собирается; mobile-first каркас (тёмная тема, нижняя таб-навигация, 4 страницы-заглушки); запуск `dotnet run` → http://localhost:5264, с телефона — по IP в LAN; gh-pages не в POC.
- [Пересмотр сохранения: git push отменён → API-коммит](issues/02-github-client.md): владелец 2026-12-13 отменил «полноценный git commit/push» из браузера — github.com не отдаёт CORS на git smart-HTTP endpoints (проверено live, [research](research-github-as-db.md)); сохранение = Contents API PUT на каждый автосохранение, Git Data API — запасной путь для multi-file commit.
- [GitHubClient: чтение и запись тренировок через API](issues/02-github-client.md): TokenStore (PAT + owner/repo/branch в localStorage) + GitHubClient (Contents API: список/чтение `data/`, PUT-автосейв с sha-ретраем при 409, кэш списка с TTL 10 с, типизированные ошибки 401/403/rate-limit/offline) + экран Настроек с вводом и проверкой токена; формат — `data/<date>-<slug>.json`, camelCase-JSON модели POC; 41 unit-тест (без сети), все зелёные.
- [Запись тренировки](issues/03-workout-record.md): экран /record — дата сегодня автоматически (перезаход в тот же день подтягивает тренировку из репо), добавление упражнений и подходов, WorkoutAutosaver (debounce 2 с → один PUT снимка-копии, flush при уходе с экрана), индикатор «ожидает / сохраняется / сохранено / ошибка» + «Повторить»; сбой PUT не ломает ввод (снимок в очереди, повтор кнопкой или новым изменением); 49 unit-тестов, все зелёные.
- [Просмотр: список тренировок и история по упражнению](issues/04-history.md): экраны /history (список тренировок → карточка тренировки) и /exercises (список упражнений из сохранённых тренировок → хронология подходов); агрегация — чистая логика ExerciseHistory (имена объединяются без учёта регистра), чтение через кэш GitHubClient (TTL 10 с) — на тап ни одного лишнего запроса; 11 новых тестов, всего 60 зелёных.
- [Переключатель светлой темы](issues/05-theme-toggle.md): ThemeStore (localStorage `gymtracker.theme`, по умолчанию dark), светлая палитра через `html[data-theme="light"]` (те же CSS-переменные); тема применяется ранним inline-скриптом в index.html до загрузки Blazor (без вспышки); переключатель «Тёмная/Светлая» на экране Настройки; 13 новых тестов, всего 73 зелёных.


## Открытые тикеты

<!-- не «решения»: это нарезанные задачи со статусом open; карта — только указатель на issues/ -->

- [Предзаполнение веса и повторов последним подходом](issues/06-last-set-prefill.md) — после «+ Подход» поля сразу содержат числа этого подхода.
- [Подсказка последнего подхода упражнения последней тренировкой (placeholder)](issues/07-prefill-last-workout.md) — у упражнения без подходов поля пустые, но показывают последний подход из последней тренировки как placeholder; «+ Подход» подставляет placeholder в запись.
- [Кнопки +/− у веса и повторов](issues/08-stepper-buttons.md) — шаг 1 под каждым полем, дробная часть веса сохраняется, нижние границы 0 / 1, ввод с клавиатуры остаётся.
- [Подсказки названий упражнений при вводе (n-gram)](issues/09-exercise-name-suggest.md) — predictive search по истории упражнений; метрика выбрана: триграммы + Dice (Левенштейн отклонён).

Порядок: 07 → 06 (AddSet переписывается один раз); 08 и 09 — независимо, в любой момент (09 задевает только блок «Новое упражнение», 08 — только блок ввода подхода).

## Not yet specified

(пусто — всё специфицировано)

## Out of scope

- gh-pages / публичный хостинг кода, отдельный публичный репо под исходники.
- Программы тренировок, измерение тела, графики и статистика (1ПМ и т.п.), несколько пользователей, синхронизация между устройствами сверх «каждый подход коммитится».