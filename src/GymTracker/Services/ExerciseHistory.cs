using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Агрегация сохранённых тренировок для экранов просмотра (без сети):
/// список упражнений и хронология подходов по упражнению.
/// Чистая логика поверх <see cref="Workout"/> — тестируется без GitHub.
/// </summary>
public static class ExerciseHistory
{
    /// <summary>
    /// Список упражнений из сохранённых тренировок: уникальные имена
    /// (без учёта регистра и крайних пробелов — «Жим лежа» и «жим лежа» — одно упражнение);
    /// отображаемое имя — написание из самой свежей тренировки с этим именем;
    /// сортировка по имени (текущая культура, без учёта регистра).
    /// </summary>
    public static IReadOnlyList<ExerciseSummary> ListExercises(IReadOnlyList<Workout> workouts)
    {
        var summaries = new Dictionary<string, ExerciseSummary>(StringComparer.OrdinalIgnoreCase);

        foreach (var workout in workouts)
        {
            var date = workout.Date.Date;
            foreach (var exercise in workout.Exercises)
            {
                var name = exercise.Name.Trim();
                if (name.Length == 0)
                {
                    continue;
                }

                if (!summaries.TryGetValue(name, out var current))
                {
                    summaries[name] = new ExerciseSummary(name, exercise.Sets.Count, date);
                    continue;
                }

                var later = date >= current.LastDate;
                summaries[name] = new ExerciseSummary(
                    later ? name : current.Name, // написание из самой свежей тренировки
                    current.SetCount + exercise.Sets.Count,
                    later ? date : current.LastDate);
            }
        }

        return summaries.Values
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Подсказка для первого подхода упражнения (тикет 07, placeholder полей ввода
    /// на /record): последний подход этой же тренировки (дата <paramref name="currentDate"/>),
    /// а если там упражнения нет — из предыдущей по дате (сегодняшняя тренировка
    /// «прошлой» не считается). Имя сравнивается так же, как в остальной агрегации —
    /// без учёта регистра и крайних пробелов; внутри тренировки берётся последний
    /// подход по порядку записи. Тренировки в любом порядке.
    /// </summary>
    /// <returns>null, если подходящей прошлой тренировки нет или в ней у упражнения нет подходов.</returns>
    public static WorkoutSet? LastSetBefore(IReadOnlyList<Workout> workouts, string exerciseName, DateTime currentDate)
    {
        var target = exerciseName.Trim();
        if (target.Length == 0)
        {
            return null;
        }

        var best = (Set: (WorkoutSet?)null, Date: DateTime.MinValue);

        foreach (var workout in workouts)
        {
            var date = workout.Date.Date;
            if (date >= currentDate)
            {
                continue; // сегодняшняя тренировка и будущие — не «прошлая»
            }

            foreach (var exercise in workout.Exercises)
            {
                if (exercise.Sets.Count == 0
                    || !exercise.Name.Trim().Equals(target, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (date > best.Date) // при равных датах остаётся первая по порядку
                {
                    best = (exercise.Sets[^1], date);
                }
            }
        }

        return best.Set;
    }

    /// <summary>
    /// Хронология всех подходов по упражнению (имя — без учёта регистра и крайних пробелов):
    /// от старых тренировок к новым; внутри одной тренировки — в порядке записи подходов.
    /// </summary>
    public static IReadOnlyList<SetEntry> Timeline(IReadOnlyList<Workout> workouts, string exerciseName)
    {
        var target = exerciseName.Trim();
        var entries = new List<SetEntry>();

        foreach (var workout in workouts.OrderBy(w => w.Date))
        {
            foreach (var exercise in workout.Exercises)
            {
                if (!exercise.Name.Trim().Equals(target, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (var set in exercise.Sets)
                {
                    entries.Add(new SetEntry(workout.Date.Date, set.Weight, set.Reps));
                }
            }
        }

        return entries;
    }
}

/// <summary>
/// Итог по упражнению во всех тренировках: имя, число подходов, последняя дата.
/// Источник кандидатов подсказок /record (тикет 09) — наряду с каталогом
/// (тикет 14), но не вместо него: сиротами из истории становятся только имена,
/// не узнаваемые в полях каталога.
/// </summary>
public readonly record struct ExerciseSummary(string Name, int SetCount, DateTime LastDate);

/// <summary>Один подход в хронологии упражнения: дата тренировки, вес, повторы.</summary>
public readonly record struct SetEntry(DateTime Date, decimal Weight, int Reps);
