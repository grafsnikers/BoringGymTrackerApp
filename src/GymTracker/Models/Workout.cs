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
public sealed class Exercise
{
    public string Name { get; set; } = string.Empty;

    public List<WorkoutSet> Sets { get; set; } = new();
}

/// <summary>Один подход: вес (кг) × повторения.</summary>
public sealed class WorkoutSet
{
    public decimal Weight { get; set; }

    public int Reps { get; set; }
}