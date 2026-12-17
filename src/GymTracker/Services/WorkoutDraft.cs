using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Черновик правки сохранённой тренировки (карта .scratch/workout-editing,
/// тикет 01): клон открытой тренировки + четыре операции (числа сета, удаление
/// сета, переименование, удаление упражнения). Объекты кэша GitHubClient не
/// мутируются: источник клонируется в конструкторе, наружу отдаётся клон.
/// Чистая логика — без сети и Blazor (паттерн SetStepper/ExerciseHistory).
/// </summary>
public sealed class WorkoutDraft
{
    private readonly Workout _workout;
    private readonly Workout _original;

    public WorkoutDraft(Workout source)
    {
        _original = source.Clone();
        _workout = source.Clone();
    }

    /// <summary>Черновик тренировки — то, что уйдёт в PUT после «Сохранить».</summary>
    public Workout Workout => _workout;

    /// <summary>
    /// Любое расхождение с исходной копией (решение тикета 01, Q14): отдельного
    /// учёта «что именно тронули» нет — сравнение модели с <see cref="_original"/>.
    /// </summary>
    public bool HasChanges => !Same(_workout, _original);

    /// <summary>Исправить числа подхода (вес, повторы).</summary>
    public void SetSet(int exerciseIndex, int setIndex, decimal weight, int reps)
    {
        _workout.Exercises[exerciseIndex].Sets[setIndex] =
            new WorkoutSet { Weight = weight, Reps = reps };
    }

    /// <summary>Переименовать упражнение (имя в модели — тримнут).</summary>
    public void Rename(int exerciseIndex, string name) =>
        _workout.Exercises[exerciseIndex].Name = name.Trim();

    /// <summary>
    /// Ошибки черновика (блокируют «Сохранить», тикет 01, Q11/Q25): пустое имя,
    /// дубль имени против НОВОГО имени (без учёта регистра и крайних пробелов;
    /// дубли, уже лежавшие в файле, не блокируют), границы сета (вес ≥ 0,
    /// повторы ≥ 1 — как <see cref="SetStepper"/>).
    /// </summary>
    public IReadOnlyList<DraftError> Errors
    {
        get
        {
            var errors = new List<DraftError>();

            for (var i = 0; i < _workout.Exercises.Count; i++)
            {
                if (_workout.Exercises[i].Name.Trim().Length == 0)
                {
                    errors.Add(new DraftError(i, null, "Введите название упражнения."));
                }
            }

            // дубль: группа с одинаковым нормализованным именем, где хотя бы
            // одно имя новое (переименованное) — ошибка у переименованных
            var renamed = RenamedFlags();
            foreach (var group in _workout.Exercises
                         .Select((e, i) => (Name: ExerciseNameSuggest.Normalize(e.Name), Index: i))
                         .Where(g => g.Name.Length > 0)
                         .GroupBy(g => g.Name, StringComparer.Ordinal)
                         .Where(g => g.Count() > 1))
            {
                foreach (var member in group.Where(g => renamed[g.Index]))
                {
                    errors.Add(new DraftError(member.Index, null,
                        "Упражнение с таким именем уже есть в тренировке."));
                }
            }

            for (var e = 0; e < _workout.Exercises.Count; e++)
            {
                for (var s = 0; s < _workout.Exercises[e].Sets.Count; s++)
                {
                    var set = _workout.Exercises[e].Sets[s];
                    if (set.Weight < SetStepper.WeightMin)
                    {
                        errors.Add(new DraftError(e, s, "Введите вес: число ≥ 0 (допускается запятая или точка как разделитель)."));
                    }

                    if (set.Reps < SetStepper.RepsMin)
                    {
                        errors.Add(new DraftError(e, s, "Введите число повторений ≥ 1."));
                    }
                }
            }

            return errors;
        }
    }

    /// <summary>Признак «имя переименовано» по индексам текущей тренировки:
    /// счёт упражнений совпадает с исходным — сравнение по позиции; удаление
    /// сдвигает индексы, тогда имя считается прежнее, если оно было в исходном
    /// наборе нормализованных имён.</summary>
    private bool[] RenamedFlags()
    {
        var original = _original.Exercises.Select(e => ExerciseNameSuggest.Normalize(e.Name)).ToList();
        var flags = new bool[_workout.Exercises.Count];
        for (var i = 0; i < flags.Length; i++)
        {
            var current = ExerciseNameSuggest.Normalize(_workout.Exercises[i].Name);
            flags[i] = original.Count == _workout.Exercises.Count
                ? (i < original.Count && current != original[i])
                : !original.Contains(current);
        }

        return flags;
    }

    /// <summary>Удалить подход упражнения.</summary>
    public void RemoveSet(int exerciseIndex, int setIndex) =>
        _workout.Exercises[exerciseIndex].Sets.RemoveAt(setIndex);

    /// <summary>Удалить упражнение вместе с подходами; последнее — разрешено
    /// (решение тикета 01, Q10): карточка остаётся с нулём упражнений.</summary>
    public void RemoveExercise(int exerciseIndex) =>
        _workout.Exercises.RemoveAt(exerciseIndex);

    private static bool Same(Workout a, Workout b) =>
        a.Date == b.Date
        && a.Exercises.Count == b.Exercises.Count
        && a.Exercises.Zip(b.Exercises).All(p =>
            p.First.Name == p.Second.Name
            && p.First.Sets.Count == p.Second.Sets.Count
            && p.First.Sets.Zip(p.Second.Sets).All(s =>
                s.First.Weight == s.Second.Weight && s.First.Reps == s.Second.Reps));
}

/// <summary>Ошибка черновика: упражнение (+ подход, если ошибка о подходе) и
/// текст под полем — формулировки как на /record (тикет 04, Q11).</summary>
public sealed record DraftError(int ExerciseIndex, int? SetIndex, string Message);