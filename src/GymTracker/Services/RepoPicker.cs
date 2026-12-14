namespace GymTracker.Services;

/// <summary>
/// Логика выбора репозитория на экране «Настройки» (тикет 11-repo-picker):
/// значение по умолчанию для списка и текст fallback, когда список не загрузился.
/// </summary>
public static class RepoPicker
{
    /// <summary>Сообщение, когда по токену не найдено ни одного приватного репозитория.</summary>
    public const string EmptyListMessage =
        "По токену не найдено ни одного приватного репозитория. Введите репозиторий вручную.";

    /// <summary>Режим поля «Репозиторий»: выпадающий список или ручной ввод.</summary>
    public enum RepoMode
    {
        List,
        Manual,
    }

    /// <summary>Итог загрузки списка репозиториев для экрана «Настройки».</summary>
    public sealed record RepoLoadOutcome(
        RepoMode Mode,
        IReadOnlyList<string> Repos,
        string? CurrentRepo,
        string? Message);

    /// <summary>
    /// Состояние поля «Репозиторий» после загрузки списка:
    /// ошибка (токен невалиден / нет сети) или пустой список — ручной ввод с
    /// сообщением, сохранение не блокируется; список загружен — select.
    /// keepCurrent=true (после успешного сохранения): текущий выбор не
    /// перетирается — его нет в списке, остаётся ручной ввод с этим значением.
    /// </summary>
    public static RepoLoadOutcome ApplyLoad(
        IReadOnlyList<string> repos, string? error, string? currentRepo, bool keepCurrent)
    {
        if (!string.IsNullOrEmpty(error))
        {
            return new RepoLoadOutcome(RepoMode.Manual, Array.Empty<string>(), currentRepo, error);
        }

        if (repos.Count == 0)
        {
            return new RepoLoadOutcome(RepoMode.Manual, repos, currentRepo, EmptyListMessage);
        }

        if (keepCurrent && !string.IsNullOrWhiteSpace(currentRepo))
        {
            // есть текущий выбор — не перетираем: в списке → list, нет → manual
            var inList = ContainsRepo(repos, currentRepo);
            return new RepoLoadOutcome(
                inList ? RepoMode.List : RepoMode.Manual, repos, currentRepo, null);
        }

        return new RepoLoadOutcome(RepoMode.List, repos, DefaultSelection(repos, currentRepo) ?? currentRepo, null);
    }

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

    private static bool ContainsRepo(IReadOnlyList<string> repos, string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && repos.Any(r => string.Equals(r, name.Trim(), StringComparison.OrdinalIgnoreCase));
}
