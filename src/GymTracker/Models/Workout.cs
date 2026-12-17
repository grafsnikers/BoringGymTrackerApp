namespace GymTracker.Models;

/// <summary>
/// Тренировка: дата + список упражнений. Формат хранилища POC
/// (один JSON-файл на тренировку, data/&lt;date&gt;-&lt;slug&gt;.json).
/// Порядок полей в JSON фиксирован порядком объявления свойств —
/// round-trip сериализация детерминирована.
/// </summary>
public sealed class Workout
{
    public DateTime Date { get; set; }

    public List<Exercise> Exercises { get; set; } = new();
}

/// <summary>Упражнение внутри тренировки (например, «жим лежа»).</summary>
/// <remarks>
/// Ключ словаря в /record (Dictionary&lt;Exercise, …&gt;): Equals/GetHashCode — по
/// ссылке (дефолт object). Намеренно НЕ value-based (Name/Sets): Clone создаёт
/// семантически равный Exercise-клон, и value-equality склеил бы поля ввода
/// исходного и клона в один ключ — «предзаполнение не должно менять объект,
/// прочитанный из кэша» (WorkoutAutosaver снимает Clone'ом) перестало бы
/// выполняться. Ссылочная семантика держит инвариант: у каждого объекта в
/// _workout.Exercises своя запись в _inputs.
/// </remarks>
public sealed class Exercise
{
    public string Name { get; set; } = string.Empty;

    public List<WorkoutSet> Sets { get; set; } = new();
}

/// <summary>Расширения модели (тикет 20, дубль S3): клонирование тренировки и упражнения.</summary>
public static class WorkoutExtensions
{
    /// <summary>
    /// Глубокая копия тренировки (упражнения и подходы — новые объекты):
    /// снимки автосохранения не зависят от последующих мутаций оригинала
    /// (ввод следующего подхода). Единый дом — WorkoutAutosaver зовёт только сюда.
    /// </summary>
    public static Workout Clone(this Workout workout) => new()
    {
        Date = workout.Date,
        Exercises = workout.Exercises.Select(e => e.Clone()).ToList(),
    };

    /// <summary>
    /// Глубокая копия упражнения (подходы — новые объекты). В /record клонируется
    /// одно упражнение сохранённой тренировки: объект живёт в кэше GitHubClient
    /// и менять его мутациями экрана нельзя.
    /// </summary>
    public static Exercise Clone(this Exercise exercise) => new()
    {
        Name = exercise.Name,
        Sets = exercise.CloneSets(),
    };

    /// <summary>Копия списка подходов (новые WorkoutSet).</summary>
    public static List<WorkoutSet> CloneSets(this Exercise exercise) =>
        exercise.Sets
            .Select(s => new WorkoutSet { Weight = s.Weight, Reps = s.Reps })
            .ToList();
}

/// <summary>Один подход: вес (кг) × повторения.</summary>
public sealed class WorkoutSet
{
    public decimal Weight { get; set; }

    public int Reps { get; set; }
}