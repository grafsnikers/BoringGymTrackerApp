using System.Text.Json;
using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Сериализация снапшота истории. Настройки — те же, что у тренировок
/// (WorkoutJson.Options: camelCase, кириллица как есть, без отступов),
/// поэтому round-trip снапшота детерминирован. Битый JSON — не исключение,
/// а null: «снапшота нет» → чтение откатывается на пофайловый путь.
/// </summary>
public static class WorkoutSnapshotJson
{
    public static string Serialize(WorkoutSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot, WorkoutJson.Options);

    /// <summary>Разобрать снапшот; null — JSON битый или не является снапшотом.</summary>
    public static WorkoutSnapshot? Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<WorkoutSnapshot>(json, WorkoutJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}