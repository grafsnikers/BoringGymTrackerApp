namespace GymTracker.Models;

/// <summary>
/// Снапшот истории тренировок (паттерн snapshot + log): полный список
/// тренировок на момент сборки + манифест path → blob-sha файлов в репозитории.
/// Файл снапшота — data/snapshots/latest.json (пересобирается периодически,
/// см. WorkoutSnapshotStore). Источник истины — per-тренировочные JSON-файлы;
/// снапшот производный и восстанавливаемый.
///
/// Инвариант формата: Workouts[i] — тренировка файла, который стоит i-м по
/// сортировке ключей Manifest (Ordinal). Сортировку по дате делает клиент
/// на выходе, в снапшоте она не нужна. Порядок свойств фиксирован порядком
/// объявления — round-trip сериализация детерминирована.
/// </summary>
public sealed class WorkoutSnapshot
{
    /// <summary>Число тренировок на момент сборки (== Workouts.Count).</summary>
    public int Count { get; set; }

    /// <summary>Полный список тренировок в порядке манифеста (сортировка path, Ordinal).</summary>
    public List<Workout> Workouts { get; set; } = new();

    /// <summary>Путь файла в репозитории → blob-sha содержимого на момент сборки.</summary>
    public Dictionary<string, string> Manifest { get; set; } = new();
}