namespace GymTracker.Services;

/// <summary>
/// Относительный URI упражнения на экране «Упражнения»: тап по названию
/// в истории (/history) и в записи (/record) ведёт на страницу этого упражнения.
/// Имя уходит query-параметром <c>name</c> и экранируется (Uri.EscapeDataString):
/// в названиях бывают пробелы, «&amp;», «=» и не-ASCII, а route-сегмент
/// (/exercises/{name}) такое не переживает — слэш в имени сломал бы маршрутизацию.
/// URI относительный, без ведущего слэша (приложение живёт в подпути).
/// </summary>
public static class ExerciseLink
{
    public const string Route = "exercises";

    /// <summary>
    /// Ссылка на упражнение по имени из истории. Пустое имя (пробелы) —
    /// просто список упражнений: ссылаться не на что.
    /// </summary>
    public static string ToUrl(string exerciseName)
    {
        var name = exerciseName.Trim();
        return name.Length == 0
            ? Route
            : $"{Route}?name={Uri.EscapeDataString(name)}";
    }
}