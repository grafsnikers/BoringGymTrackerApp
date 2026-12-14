namespace GymTracker.Services;

/// <summary>
/// Логика выбора репозитория на экране «Настройки» (тикет 11-repo-picker):
/// значение по умолчанию для списка и текст fallback, когда список не загрузился.
/// </summary>
public static class RepoPicker
{
    /// <summary>Сообщение, когда по токену не найдено ни одного репозитория.</summary>
    public const string EmptyListMessage =
        "По токену не найдено ни одного репозитория. Введите репозиторий вручную.";

    /// <summary>
    /// Выбор по умолчанию для select: сохранённый репозиторий (если есть в списке,
    /// сравнение без учёта регистра — GitHub имена не различает), иначе первый;
    /// null — список пуст (UI переключается на ручной ввод).
    /// </summary>
    public static string? DefaultSelection(IReadOnlyList<string> repos, string? savedRepo)
    {
        if (repos.Count == 0)
        {
            return null;
        }

        var saved = savedRepo?.Trim();
        if (!string.IsNullOrEmpty(saved))
        {
            var match = repos.FirstOrDefault(
                r => string.Equals(r, saved, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match; // элемент из списка (регистр GitHub-овский)
            }
        }

        return repos[0];
    }
}
