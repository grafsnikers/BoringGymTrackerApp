# Устранение дублей: Pluralize, PUT-ретрай, Clone, localStorage, загрузочная обвязка страниц

Labels: wayfinder:task
Type: task
Status: open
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