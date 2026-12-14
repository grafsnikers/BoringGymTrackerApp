using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Чистая логика снапшотов истории (без сети, по образцу ExerciseHistory):
/// сверка снапшота с листингом каталога data/, решение о пересборке и сборка
/// нового снапшота. Источник истины — per-тренировочные файлы; снапшот
/// производный, его свежесть не влияет на корректность чтения благодаря sha-сверке:
/// файл берётся из снапшота только если его blob-sha совпал с sha из листинга.
/// </summary>
public static class WorkoutSnapshotStore
{
    /// <summary>Фиксированный путь снапшота в репозитории (подкаталог отделён от файлов тренировок).</summary>
    public const string SnapshotPath = "data/snapshots/latest.json";

    /// <summary>Сообщение commit-а пересборки (отличимо от "workout: …").</summary>
    public const string RebuildCommitMessage = "snapshot: обновлён снапшот истории";

    /// <summary>
    /// Порог пересборки: абсолютная разница между числом файлов в data/
    /// и числом тренировок в снапшоте (рост ИЛИ удаление) ≥ порога → пересобрать.
    /// </summary>
    public const int RebuildThreshold = 20;

    /// <summary>Файл из листинга каталога data/: путь и blob-sha содержимого.</summary>
    public sealed record FileEntry(string Path, string Sha);

    /// <summary>Связка «файл ↔ его содержимое»: путь, sha и разобранный workout.</summary>
    public sealed record SnapshotEntry(string Path, string Sha, Workout Workout);

    /// <summary>
    /// Результат сверки: Known — тренировки, взятые прямо из снапшота (sha совпал);
    /// PathsToFetch — пути, которые нужно прочитать из репозитория поодиночно
    /// (новый файл, изменённый файл).
    /// </summary>
    public sealed record ReconcileResult(
        IReadOnlyList<SnapshotEntry> Known,
        IReadOnlyList<string> PathsToFetch);

    /// <summary>
    /// Сверить листинг файлов с снапшотом. Снапшот отсутствует или неконсистентен
    /// (counts расходятся) → полный откат: все файлы в PathsToFetch (прежнее
    /// поведение N+1). Иначе: sha совпал → тренировка из снапшота; файл из
    /// манифеста, отсутствующий в листинге (удалён), — просто пропускается.
    /// </summary>
    public static ReconcileResult Reconcile(IReadOnlyList<FileEntry> files, WorkoutSnapshot? snapshot)
    {
        if (!IsConsistent(snapshot))
        {
            return new ReconcileResult(
                Array.Empty<SnapshotEntry>(),
                files.Select(f => f.Path).ToList());
        }

        var workoutsByPath = PairManifestWithWorkouts(snapshot!);
        var known = new List<SnapshotEntry>();
        var toFetch = new List<string>();

        foreach (var file in files)
        {
            if (workoutsByPath.TryGetValue(file.Path, out var workout)
                && snapshot!.Manifest[file.Path] == file.Sha) // == для string — Ordinal
            {
                known.Add(new SnapshotEntry(file.Path, file.Sha, workout));
            }
            else
            {
                toFetch.Add(file.Path);
            }
        }

        return new ReconcileResult(known, toFetch);
    }

    /// <summary>
    /// Нужна ли пересборка: снапшота нет — строить, только когда файлов уже
    /// не меньше порога (иначе снапшот бессмысленен); снапшот есть — при
    /// абсолютном отставании ≥ порога (в обе стороны: и рост, и удаления).
    /// Пустой листинг — никогда (нечего снапшотить).
    /// </summary>
    public static bool NeedsRebuild(int fileCount, WorkoutSnapshot? snapshot)
    {
        if (fileCount == 0)
        {
            return false;
        }

        return snapshot is null
            ? fileCount >= RebuildThreshold
            : Math.Abs(fileCount - snapshot.Count) >= RebuildThreshold;
    }

    /// <summary>
    /// Собрать снапшот из связок «путь ↔ workout»: манифест сортируется по
    /// ключу (Ordinal), workouts — в том же порядке (инвариант формата),
    /// Count = Workouts.Count. Порядок входных записей не важен — результат
    /// детерминирован.
    /// </summary>
    public static WorkoutSnapshot BuildSnapshot(IReadOnlyList<SnapshotEntry> entries)
    {
        var sorted = entries
            .OrderBy(e => e.Path, StringComparer.Ordinal)
            .ToList();

        return new WorkoutSnapshot
        {
            Count = sorted.Count,
            Workouts = sorted.Select(e => e.Workout).ToList(),
            Manifest = sorted.ToDictionary(e => e.Path, e => e.Sha, StringComparer.Ordinal),
        };
    }

    /// <summary>
    /// Снапшот пригоден к сверке, если все три числа сходятся и пары
    /// «манифест ↔ workouts» не пусты-неполны. Явный null-контент из JSON
    /// (Workouts/Manifest = null) тоже неконсистентен.
    /// </summary>
    private static bool IsConsistent(WorkoutSnapshot? snapshot) =>
        snapshot is not null
        && snapshot.Workouts is not null
        && snapshot.Manifest is not null
        && snapshot.Count == snapshot.Workouts.Count
        && snapshot.Workouts.Count == snapshot.Manifest.Count
        && snapshot.Manifest.Values.All(sha => sha is not null);

    /// <summary>
    /// Пара «путь → тренировка» по инварианту формата: ключи манифеста
    /// сортируются (Ordinal), i-й ключ ↔ i-я тренировка. Сортировка защитная —
    /// BuildSnapshot уже кладёт workouts в порядке манифеста.
    /// </summary>
    private static Dictionary<string, Workout> PairManifestWithWorkouts(WorkoutSnapshot snapshot)
    {
        var keys = snapshot.Manifest.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        var result = new Dictionary<string, Workout>(StringComparer.Ordinal);

        for (var i = 0; i < keys.Count && i < snapshot.Workouts.Count; i++)
        {
            if (snapshot.Workouts[i] is not null)
            {
                result[keys[i]] = snapshot.Workouts[i];
            }
        }

        return result;
    }
}