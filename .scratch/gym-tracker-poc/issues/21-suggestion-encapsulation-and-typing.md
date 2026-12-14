# Инкапсуляция ExerciseSuggestion и типизация data clumps

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Задача: закрыть два подтверждённых пункта (находки S6 и S7 ревью 2026-12-14) — инкапсуляция скоринг-интернала за `ExerciseSuggestion` и типизация data clumps. Только механика — решений владельца не требуется.**

### 1. ExerciseSuggestion публично несёт скоринг-интернал (S7)

`src/GymTracker/Services/ExerciseSuggestion.cs:41-49` — публичные `Score`, `WinningDice`, `IsMuscleTier`, `CatalogIndex`, `TextFields`. Страница лезет за ними наружу: `src/GymTracker/Pages/Record.razor:194-198` делает `ExerciseCatalog.All[index].MuscleGroup`, беря `CatalogIndex` из подсказки. Плюс параметр `catalog` у `ExerciseNameSuggest.Suggest` вызывающим никогда не передаётся (Speculative Generality).

**Правка:**
- Спрятать скоринг-интернал: `Score`/`WinningDice`/`IsMuscleTier`/`TextFields` → внутренние (private/internal или вложенный тип, не видный странице). Странице нужен только `Display`, `SetCount`, `Origin` и мышечная подпись.
- Убрать `ExerciseCatalog.All[index].MuscleGroup` из Record: пусть `ExerciseSuggestion` сам несёт нужное UI-поле (например, `MuscleLabel` — готовая подпись мышечной группы), страница не знает про `CatalogIndex`.
- Параметр `catalog` у `Suggest`: либо удалить (если всегда берётся из `ExerciseCatalog.All` внутри), либо оставить с дефолтом и явным назначением — но не «висящим». Проверить все вызовы.

**Скоуп:** только устранение leak'а интернала и неиспользуемого параметра; формула скоринга тикета 14 не менять (она заморожена — см. map.md «Decisions so far»).

### 2. Data clumps / Primitive Obsession (S6)

Три кучки «полей, кочующих вместе»:

- **`SettingsSaveInput`** — `src/GymTracker/Services/SettingsSaver.cs:4-10`: positional record из 6 строк/булей. Вызывается позиционно (`Settings.razor`), риск перестановки. **Правка:** именованные параметры / явный record с именованными полями (или класс с сеттерами).
- **Тема как `string`** — `src/GymTracker/Services/ThemeStore.cs:16-17`: константы `Dark`/`Light` вместо enum. **Правка:** `enum Theme { Dark, Light }` (или `ThemeMode`), `ThemeStore` хранит/возвращает enum, серилизация в localStorage — строковое имя. Конверсия в `html[data-theme]` — `.Name.ToLowerInvariant()` или map.
- **Пары `_inputs[i]` ↔ `_workout.Exercises[i]`** — `src/GymTracker/Pages/Record.razor:200-213, 264-279, 328, 338, 391, 402`: поля ввода привязаны к упражнениям по индексу. **Правка:** объединить пару в один тип (например, `record ExerciseInput(string Weight, string Reps)` + список, либо обёртка `ExerciseEntry { WorkoutExercise; Inputs }`). Это самый инвазивный подпункт — допустимо отложить, если S7 закрыт, но тогда зафиксировать в тикете «подпункт 2c отложен, причина».

### Критерии приёмки

- `dotnet build src/GymTracker` — 0 ошибок, 0 warnings.
- `dotnet test` — все зелёные; тесты ExerciseNameSuggest/ExerciseCatalog не регрессируют (формула 14 не тронута).
- S7: страница не читает `Score/WinningDice/IsMuscleTier/CatalogIndex/TextFields`; мышечная подпись приходит из самого `ExerciseSuggestion`.
- S6: как минимум `SettingsSaveInput` и тема типизированы; пары `_inputs[i]` — либо типизированы, либо явно отложены с записью в map.md.
- map.md: результат — запись в «Decisions so far», запись в «Открытые тикеты» очищена.

Источник: ревью 2026-12-14 (находки S6, S7)

## Answer

Закрыт 2026-12-14 (task/AFK). Сделаны оба пункта, включая инвазивный подпункт 2c (не отложен). Формула скоринга тикета 14 не тронута.

### 1. S7 — скоринг-интернал за инкапсуляцией

`Services/ExerciseSuggestion.cs`: `ExerciseSuggestion` — публичная модель **только для UI**: `Display`, `SetCount`, `Origin` и новое `MuscleLabel` (готовая подпись мышечных групп; разделитель « · » — в сервисе, не на странице). Скоринг-интернал (`TextFields`, `Score`, `WinningDice`, `IsMuscleTier`, `CatalogIndex`) переехал в `internal sealed record ExerciseCandidate` (там же) с проекцией `ToSuggestion()`.

**Почему отдельный тип, а не `internal`-поля на самой подсказке:** `Record.razor` и сервисы — в одной сборке, `internal` страницу не останавливает (`InternalsVisibleTo` — про *другие* сборки). Доступ реально закрывает только тип, которого страница не держит.

`ExerciseNameSuggest` — два входа: публичный `Suggest(history, query)` (проекции для UI) и `internal Rank(history, query)` (кандидаты с интерналом — через них тесты формулы). Параметр `catalog` **удалён** как Speculative Generality: он не передавался ни из одного вызова (в т.ч. в тестах), каталог берётся из `ExerciseCatalog.All`.

`/record`: метод `CatalogMuscleGroups` и чтение `CatalogIndex` удалены; подпись рисуется при непустом `MuscleLabel`. Условие раньше было `Origin != History` — для текущего каталога результат тот же (пустых `MuscleGroup` у записей нет, у сироты подписи нет), но новое условие не зависит от того, что «у сироты групп нет».

### 2. S6 — data clumps

- **`SettingsSaveInput`** — positional record → класс с `init`-свойствами: позиционное конструирование больше не компилируется, перестановка «токен вместо сохранённого owner» невозможна. Вызовы (`Settings.razor`, хелпер `Input(...)` в тестах) — именованные поля.
- **Тема** — `enum Theme { Dark, Light }` (новый `Services/Theme.cs`); `ThemeStore.GetAsync/SetAsync/ApplyAsync` работают с enum. В localStorage и аргумент JS-хелпера по-прежнему идёт имя нижним регистром («dark»/«light») — формат не менялся, сохранения прежних версий читаются; неизвестное/пустое значение → тёмная, как раньше. Константы `ThemeStore.Dark/Light` удалены.
- **Подпункт 2c — сделан.** `_inputs` был `List<SetInputs>` с индексной парой ↔ `_workout.Exercises[i]` (инвариант «списки добавляются синхронно, упражнения не удаляются» держал верность вручную) → `Dictionary<Exercise, SetInputs>` с ключом-объектом упражнения. Инварианта больше нет: поля не могут принадлежать чужому упражнению, индекс не протаскивается в обработчики (`AddSet`/`StepWeight`/`StepReps`/`BaseValues`/`Hint` теперь принимают `Exercise`), разметка — `@foreach` вместо `@for` с замыканием `index`. `Exercise` — sealed class без переопределённого `Equals`, ключ по ссылке (при переходе модели на record с value-equality понадобится явный comparer — см. «Проверка»); `FocusWeightAsync` (позиция в DOM) индексы не трогает.

### Проверка

- `dotnet build GymTracker.slnx` — 0 ошибок, 0 предупреждений.
- `dotnet test` — **272/272**, число тестов не изменилось (нетто 0). В `ExerciseNameSuggestTests` +2 новых `Fact` (`Suggest_MuscleLabel_ПриходитИзПодсказки`, `Suggest_Orphan_MuscleLabelПустой`); в `ThemeStoreTests` теория `Set_НеизвестноеЗначение_НормализуетВТёмную` (3 InlineData) заменена одним `Fact` `Set_ЗначениеВХранилище_ИмяТемыНижнимРегистром` — с enum «мусорное значение» в `SetAsync` невыразимо, а её смысл покрывает нетронутая `Get_НеизвестноеЗначение_ТёмнаяПоУмолчанию` (4 InlineData). Итого +2 − 2 = 0. Тесты формулы 14 переведены на `Rank` (10 вызовов, где проверяются `Score`/`IsMuscleTier`/`CatalogIndex`), остальные остались на публичном `Suggest`.
- Headless-смоун `/record` (Playwright/Edge, 390×844, без токена): «жим» → 5 подсказок с подписями мышечных групп → тап = канон → «+ Добавить упражнение» → «60»/«8» → «+ Подход» → строка «60 кг × 8 повторов» → «Вес: плюс 1 кг» → «+ Подход» → «61 кг × 8 повторов». Console errors — нет.
- Headless-смоун `/settings`: «Светлая» → `data-theme=light`, `localStorage=light`; «Тёмная» → `dark`/`dark`. Console errors — нет.
- Workflow-верификация перед коммитом (три линзы — корректность / регрессия поведения / полнота по критериям приёмки; каждая находка отдельно опровергалась адверсарным агентом): **подтверждённых дефектов нет**. Две находки не подтвердились и остаются здесь как preventive-заметки, а не как правки:
  1. `Dictionary<Exercise, SetInputs>` опирается на reference-equality `Exercise` (sealed class без переопределения `Equals`). Сейчас это ровно то, что нужно, и пути создания упражнения кладут в ключ тот же объект, что уходит в `_workout.Exercises`. Но если модель когда-нибудь станет record с value-equality, два одинаковых по содержимому упражнения начнут схлопываться в один ключ — тогда понадобится явный `IEqualityComparer<Exercise>`.
  2. Арифметика числа тестов в этом Answer была записана неточно («−3 InlineData» без упоминания замены на один `Fact`) — переписана выше; на код и на проверку не влияла.

### Что не менялось

Формула тикета 14 (порог 0,34, мышечный ярус, сортировочный конвейер, EXACT) — заморожена, как требует тикет. Поведение UI — то же: подписи, канон при тапе, предзаполнение (06), подсказка прошлого подхода (07), степпер (08).