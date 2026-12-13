using System.Text;

namespace GymTracker.Services;

/// <summary>
/// Имя файла тренировки: &lt;date&gt;-&lt;slug&gt;.json.
/// Slug берётся из имени первой записи тренировки и детерминирован:
/// только строчные латинские буквы, цифры и дефисы; пробелы → дефисы;
/// нераспознаваемые символы (кириллица, пунктуация и т.п.) отбрасываются;
/// если slug получился пустым — fallback "workout". Транслит не делается.
/// </summary>
public static class WorkoutFileName
{
    public const string FallbackSlug = "workout";

    /// <summary>Имя файла для тренировки указанной даты и имени первой записи.</summary>
    public static string Build(DateTime date, string? firstExerciseName) =>
        Build(date.ToString("yyyy-MM-dd"), firstExerciseName);

    /// <summary>Имя файла для строки даты (yyyy-MM-dd) и имени первой записи.</summary>
    public static string Build(string dateIso, string? firstExerciseName) =>
        $"{dateIso}-{BuildSlug(firstExerciseName)}.json";

    /// <summary>Полный путь файла в репозитории: data/&lt;date&gt;-&lt;slug&gt;.json.</summary>
    public static string BuildPath(DateTime date, string? firstExerciseName) =>
        $"data/{Build(date, firstExerciseName)}";

    /// <summary>Slug из имени упражнения (см. правила выше).</summary>
    public static string BuildSlug(string? exerciseName)
    {
        if (string.IsNullOrWhiteSpace(exerciseName))
        {
            return FallbackSlug;
        }

        var result = new StringBuilder(exerciseName.Length);
        var lastWasHyphen = true; // ведущие дефисы отбрасываем

        foreach (var ch in exerciseName)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasHyphen && result.Length > 0)
                {
                    result.Append('-');
                    lastWasHyphen = true;
                }

                continue;
            }

            if (ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                result.Append(char.ToLowerInvariant(ch));
                lastWasHyphen = false;
                continue;
            }

            if (ch == '-' || ch == '_')
            {
                if (!lastWasHyphen && result.Length > 0)
                {
                    result.Append('-');
                    lastWasHyphen = true;
                }

                continue;
            }

            // нераспознаваемый символ (кириллица, пунктуация, пробелы Unicode и т.п.) — отбрасываем
        }

        // завершающий дефис (от хвостового пробела) не нужен
        while (result.Length > 0 && result[result.Length - 1] == '-')
        {
            result.Length--;
        }

        return result.Length == 0 ? FallbackSlug : result.ToString();
    }
}