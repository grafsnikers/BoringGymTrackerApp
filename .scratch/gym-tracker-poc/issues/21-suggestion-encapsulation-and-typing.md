# Инкапсуляция ExerciseSuggestion и типизация data clumps

Labels: wayfinder:task
Type: task
Status: open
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