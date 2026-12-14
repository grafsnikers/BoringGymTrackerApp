# Устранение дублей: Pluralize, PUT-ретрай, Clone, localStorage, загрузочная обвязка страниц

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Задача: закрыть пять подтверждённых дублей кода (находки S1–S5 ревью 2026-12-14). Только механика — решений владельца не требуется; для каждого дубля указан естественный дом общей логики.**

Дубли подтверждены верификатором (exists=true), это judgment calls по smell-базейлину Флаулера (Duplicated Code), не hard violations — но пять одинаковых мест — сигнал, что логику стоит собрать.

### 1. `Pluralize` — дословный дубль (S1)

`src/GymTracker/Pages/History.razor:120-128` и `src/GymTracker/Pages/Exercises.razor:120-128` — идентичная функция склонения («N тренировок/упражнений»): mod 100/10, switch, сборка «{count} {form}».
**Правка:** вынести в общий хелпер. Кандидаты: статический метод в `Services/ExerciseHistory.cs` (там уже живёт агрегация) либо новый `Services/RussianPluralization.cs`. Оба файла вызывают один код.

### 2. PUT с 409-ретраем — два одинаковых цикла (S2)

`src/GymTracker/Services/GitHubClient.cs`: `SaveWorkoutAsync` (~212-227) и `PutSnapshotAsync` (~347-364) — одинаковая последовательность `TryGetShaAsync` → `CreatePutRequest` → повтор при 409 (sha-ретрай, тикет 02).
**Правка:** обобщить в `PutFileWithRetryAsync(GitHubConfig config, string path, string message, string json)` — оба метода вызывают её. Поведение (ретрай при 409, типы ошибок) не менять.

### 3. Deep-copy `Workout` — два клона (S3)

`src/GymTracker/Services/WorkoutAutosaver.cs:163-175` (`Clone`) и идентичный inline-клон в `src/GymTracker/Pages/Record.razor` (~264-279). Логика клонирования в двух местах расходится с риском.
**Правка:** метод `Workout.Clone()` в `src/GymTracker/Models/Workout.cs`; `WorkoutAutosaver.Clone` и Record вызывают его. Если клонирование нужно только autosaver'у — допустимо оставить `Clone` там, но тогда Record зовёт `WorkoutAutosaver.Clone` (один код), а не свой inline.

### 4. Обвязка localStorage — два идентичных набора (S4)

`src/GymTracker/Services/TokenStore.cs:81-116` (`GetItemAsync` 81-92, `SetItemAsync` 94-104, `RemoveItemAsync` 106-116) и `src/GymTracker/Services/ThemeStore.cs:63-86` (`GetItemAsync` 63-74, `SetItemAsync` 76-86) — идентичные приватные методы через `IJSRuntime` с `catch (JSException)`.
**Правка:** общий хелпер `Services/LocalStorage.cs` (статические `GetAsync/SetAsync/RemoveAsync(IJSRuntime, key)`); оба стора вызывают его. Семантику глотания `JSException` не менять.

### 5. Загрузочная/ошибочная обвязка страниц — три копии (S5)

Трёхчастный `try/catch (GithubNotConfigured / GithubApi / GithubNetwork)` + поля `_loading`/`_error`/`_notConfigured` (или `_loadWarning`) + идентичный markup ошибки со ссылкой на Настройки повторены на трёх страницах:
- `src/GymTracker/Pages/Record.razor:253-301` (try/catch), `:162-164` (поля), `:38-52` (markup);
- `src/GymTracker/Pages/History.razor:92-118` (`LoadAsync`), `:8-21` и `:81-83` (поля + markup);
- `src/GymTracker/Pages/Exercises.razor:83-112` (`LoadAsync`), `:8-21` и `:74-76` (поля + markup).

**Правка:** общий компонент/рендер-фрагмент загрузки/ошибки (например, `Shared/LoadingErrorState.razor` или статический рендерер). Страницы остаются тонкими: свой `LoadAsync` + вызов общего компонента. **Скоуп:** только устранение дубля обвязки; поведение (типизированные ошибки тикета 02, «Повторить», ссылка на Настройки) не менять. Это самый крупный пункт — если кажется тяжёлым, допустимо зафиксировать в тикете «делается последним, опционально», но S1–S4 закрыть обязательно.

### Критерии приёмки

- `dotnet build src/GymTracker` — 0 ошибок, 0 warnings.
- `dotnet test` — все зелёные (сейчас 218 + возможные новые; поведение не регрессирует).
- Каждый из пяти дублей: единый дом логики существует, оба (все) прежних места вызывают его; поведение идентично прежнему (для PUT-ретрая и localStorage — especially).
- Страницы: загрузочная/ошибочная обвязка не задваивается (если S5 сделан).
- map.md: результат тикета — запись в «Decisions so far» (что собрано), запись в «Открытые тикеты» очищена.

Источник: ревью 2026-12-14 (находки S1–S5)

## Answer

Все пять дублей закрыты (task/AFK, 2026-12-14), поведение идентично прежнему:

1. **S1 Pluralize** → `Services/RussianPluralization.cs` (статический `Pluralize(count, one, few, many)`); локальные копии удалены из `History.razor` и `Exercises.razor`, страницы зовут общий код.
2. **S2 PUT-ретрай** → `GitHubClient.PutFileWithRetryAsync(config, path, message, json)`: GET sha (404 → без sha) → PUT → один повтор при 409 → `EnsureSuccessAsync`. `SaveWorkoutAsync` и `PutSnapshotAsync` — тонкие вызовы; инвалидация `_cache` осталась в `SaveWorkoutAsync` (снапшот кэш не инвалидирует — как раньше).
3. **S3 Clone** → extension-методы в `Models/Workout.cs` (`WorkoutExtensions`): `Workout.Clone()` (зовёт `Exercise.Clone()`, тот — `CloneSets()`); `WorkoutAutosaver.Clone` удалён, `NotifyChanged` зовёт `snapshot.Clone()`. В Record inline-клон заменён на `exercise.Clone()` + `new Exercise { Name, Sets }` — тот же код, что внутри `Workout.Clone()`; поведение прежнее: `InputTexts` читает оригинал, мутируется копия.
4. **S4 localStorage** → `Services/LocalStorage.cs` (статические `GetAsync/SetAsync/RemoveAsync(IJSRuntime, key)`); `GitHubSettingsStore` и `ThemeStore` — делегаты на общий код, глотание `JSException` сохранено.
5. **S5 обвязка ошибок** (не отложен — сделан) → `Shared/LoadFailureCard.razor` с параметрами `Message`/`NotConfigured`/`Muted`: общий markup карточки ошибки со ссылкой на «Настройки»; `/history` и `/exercises` рендерят её в блокирующем виде (⛔, `--danger`), `/record` — с `Muted="true"` (⚠️, `--text-muted`) — различие вариантов сохранено как параметр, а не дубль. try/catch на страницах остался (тексты ошибок у страниц свои) — задвоился только markup.

Проверка: `dotnet build` 0/0; `dotnet test` 272/272 (234 было + 38 новых: 20 склонение, 7 localStorage, 6 клон, PUT-ретрай и localStorage-делегаты покрыты существующими тестами GitHubClient/ThemeStore/GitHubSettingsStore, которые не правились); headless-смоун без токена (fresh-профиль): /history и /exercises — красная карточка + ссылка, /record — приглушённое предупреждение + ссылка, console errors пустые, скриншоты сверены визуально.

Одно отклонение от формулировки тикета (мелочь): для Record тикет предлагал «вызвать `WorkoutAutosaver.Clone`» — метод остался приватным в autosaver'е до правки; выбран вариант с домом в модели (`Workout.Clone()`), тикет сам его называл первым кандидатом. Workflow-верификация (5 линз: PUT-ретрай, клон, localStorage, markup, тесты/мёртвый код — каждая против diff 90e1fbe..abf4887): все пять — поведение сохранено, находок нет (контр-опровержение не потребовалось); единственная придирка — неточный doc-comment в WorkoutCloneTests (Record зовёт CloneSets, не Exercise.Clone) — исправлен коммитом f0d3d12, 272/272 зелёных.