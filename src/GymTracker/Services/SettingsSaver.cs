namespace GymTracker.Services;

/// <summary>Ввод «Проверить и сохранить» на экране Настроек.</summary>
public sealed record SettingsSaveInput(
    string? TokenInput,
    string? SavedToken,
    bool TokenSaved,
    string? OwnerInput,
    string? RepoInput,
    string? BranchInput);

/// <summary>Результат сохранения: значения, ушедшие в TokenStore.</summary>
public sealed record SettingsSaveOutcome(string Login, string Owner, string Repo, string Branch);

/// <summary>
/// Проверка токена и сохранение настроек репозитория (экран «Настройки»).
/// Owner: берётся из введённого значения; если поле пустое — подставляется
/// login из ответа GET /user (fine-grained PAT привязан к одному репозиторию,
/// тикет 10-owner-from-token). Введённый вручную owner не перетирается
/// (кейс организации, где login токена ≠ owner репозитория).
/// </summary>
public sealed class SettingsSaver(GitHubClient github, TokenStore tokens)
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

        // проверка токена до сохранения: GET /user
        var login = await github.ValidateTokenAsync(tokenToUse);

        var owner = ResolveOwner(input.OwnerInput, login);
        if (owner.Length == 0)
        {
            // поле owner пустое и login из GET /user не пришёл: определить
            // владельца нечем — ошибка сохранения, а не пустой owner в хранилище
            throw new GithubNotConfiguredException(
                "Не удалось определить владельца репозитория по токену (GET /user не вернул login). " +
                "Укажите owner вручную на экране «Настройки».");
        }

        var repo = input.RepoInput?.Trim() ?? string.Empty;
        var branch = TokenStore.NormalizeBranch(input.BranchInput);

        await tokens.SetTokenAsync(tokenToUse);
        await tokens.SetOwnerAsync(owner);
        await tokens.SetRepoAsync(repo);
        await tokens.SetBranchAsync(branch);

        return new SettingsSaveOutcome(login, owner, repo, branch);
    }

    /// <summary>Owner для сохранения: введённое значение, иначе login из GET /user.</summary>
    private static string ResolveOwner(string? ownerInput, string? login) =>
        string.IsNullOrWhiteSpace(ownerInput) ? (login ?? string.Empty).Trim() : ownerInput.Trim();
}
