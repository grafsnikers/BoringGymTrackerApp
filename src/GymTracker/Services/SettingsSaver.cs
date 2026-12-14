namespace GymTracker.Services;

/// <summary>
/// Ввод «Проверить и сохранить» на экране Настроек. Не positional record
/// (тикет 21, находка S6 — data clump из семи однотипных полей): только
/// именованные свойства, чтобы перестановка аргументов на вызывающем не
/// компилировалась — «токен вместо сохранённого owner» был бы тихим багом.
/// </summary>
/// <param name="TokenInput">Токен из поля ввода; пустой — брать сохранённый.</param>
/// <param name="SavedToken">Токен из хранилища (для сравнения «токен сменился»).</param>
/// <param name="TokenSaved">Есть ли сохранённый токен вовсе.</param>
/// <param name="SavedOwner">Owner из хранилища (не из поля: поле могло
/// подставить дефолт appsettings.json).</param>
/// <param name="OwnerInput">Значение поля owner.</param>
/// <param name="RepoInput">Репозиторий из поля ввода.</param>
/// <param name="BranchInput">Ветка из поля ввода.</param>
public sealed class SettingsSaveInput
{
    public string? TokenInput { get; init; }

    public string? SavedToken { get; init; }

    public bool TokenSaved { get; init; }

    public string? SavedOwner { get; init; }

    public string? OwnerInput { get; init; }

    public string? RepoInput { get; init; }

    public string? BranchInput { get; init; }
}

/// <summary>Результат сохранения: значения, ушедшие в GitHubSettingsStore.</summary>
public sealed record SettingsSaveOutcome(string Login, string Owner, string Repo, string Branch);

/// <summary>
/// Проверка токена и сохранение настроек репозитория (экран «Настройки»).
/// Owner — единственный источник: токен. Сохранённый owner никогда не
/// перетирается введённым значением поля (тикет 17-owner-deadend-unblock,
/// иначе неверный owner из старых настроек был бы нечем исправить — поле
/// owner в UI disabled). Смена токена переподставляет owner из login
/// нового токена (GET /user); при пустом login остаётся сохранённый owner;
/// при первом сохранении — введённое значение поля или login (тикет 10).
/// Перед записью в GitHubSettingsStore репозиторий проверяется запросом GET /repos/{owner}/{repo}
/// (тикет 18): при 404 или неверном repo ничего не сохраняется — иначе опечатка
/// в имени репозитория выглядела бы как «тренировок пока нет».
/// </summary>
public sealed class SettingsSaver(GitHubClient github, GitHubSettingsStore tokens)
{
    /// <summary>Токен для операции: введённый в поле, иначе сохранённый; trim.</summary>
    public static string ResolveToken(string? tokenInput, string? savedToken) =>
        !string.IsNullOrWhiteSpace(tokenInput)
            ? tokenInput.Trim()
            : (savedToken ?? string.Empty).Trim();

    public async Task<SettingsSaveOutcome> SaveAsync(SettingsSaveInput input)
    {
        var tokenToUse = ResolveToken(input.TokenInput, input.SavedToken);
        // ни введённого токена, ни сохранённого — ошибка ввода
        if (tokenToUse.Length == 0 && !input.TokenSaved)
        {
            throw new GithubNotConfiguredException(
                "Введите GitHub-токен (fine-grained PAT).");
        }

        var tokenChanged = !string.Equals(tokenToUse, (input.SavedToken ?? string.Empty).Trim(),
            StringComparison.Ordinal);

        // проверка токена до сохранения: GET /user
        var login = await github.ValidateTokenAsync(tokenToUse);

        var owner = ResolveOwner(input.OwnerInput, login, tokenChanged, input.SavedOwner);
        if (owner.Length == 0)
        {
            // определить владельца нечем: нет ни сохранённого owner, ни login
            // из GET /user — ошибка сохранения, а не пустой owner в хранилище
            throw new GithubNotConfiguredException(
                "Не удалось определить владельца репозитория по токену " +
                "(GET /user не вернул login, сохранённого owner нет). " +
                "Проверьте токен и попробуйте сохранить снова.");
        }

        var repo = input.RepoInput?.Trim() ?? string.Empty;
        var branch = GitHubSettingsStore.NormalizeBranch(input.BranchInput);

        // репозиторий проверяется до записи в GitHubSettingsStore (тикет 18): при 404
        // (репозитория нет либо токену нет доступа) не сохраняется ничего —
        // ни токен, ни owner/repo/branch. Пустой repo — та же ошибка
        // «Репозиторий не задан…», что и при чтении настроек, и запрос не уходит.
        await github.CheckRepositoryAsync(owner, repo, tokenToUse);

        await tokens.SetTokenAsync(tokenToUse);
        await tokens.SetOwnerAsync(owner);
        await tokens.SetRepoAsync(repo);
        await tokens.SetBranchAsync(branch);

        return new SettingsSaveOutcome(login, owner, repo, branch);
    }

    /// <summary>
    /// Owner для сохранения (решение владельца 2026-12-14, тикет 17):
    /// токен — единственный источник owner. При смене токена (tokenChanged) —
    /// login из GET /user нового токена; если login пуст, остаётся сохранённый
    /// owner (savedOwner). При первом сохранении (сохранённого owner нет) —
    /// введённое значение поля (единственная точка ввода, до сохранения оно
    /// ещё не «залипло»), иначе login из GET /user.
    /// </summary>
    private static string ResolveOwner(string? ownerInput, string? login, bool tokenChanged, string? savedOwner)
    {
        var trimmedLogin = (login ?? string.Empty).Trim();
        var trimmedInput = (ownerInput ?? string.Empty).Trim();
        var trimmedSaved = (savedOwner ?? string.Empty).Trim();

        if (tokenChanged && trimmedSaved.Length == 0)
        {
            // первое сохранение: сохранённого owner нет — приоритет введённому
            return trimmedInput.Length > 0 ? trimmedInput : trimmedLogin;
        }

        if (tokenChanged)
        {
            return trimmedLogin.Length > 0 ? trimmedLogin : trimmedSaved;
        }

        return trimmedSaved.Length > 0 ? trimmedSaved : trimmedLogin;
    }
}
