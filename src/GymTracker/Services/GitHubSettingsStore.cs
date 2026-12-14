using Microsoft.JSInterop;

namespace GymTracker.Services;

/// <summary>Учетные данные GitHub: токен + репозиторий + ветка.</summary>
public sealed class GitHubCredentials
{
    public string Token { get; set; } = string.Empty;

    public string Owner { get; set; } = string.Empty;

    public string Repo { get; set; } = string.Empty;

    public string Branch { get; set; } = GitHubSettingsStore.DefaultBranch;
}

/// <summary>
/// Хранилище fine-grained PAT и настроек репозитория в localStorage браузера
/// (ключи с префиксом "gymtracker."). Ввод — один раз на экране «Настройки».
/// Если localStorage недоступен (например, приватный режим), настройки
/// просто не сохраняются между сессиями — приложение продолжает работать.
/// </summary>
public sealed class GitHubSettingsStore
{
    public const string DefaultBranch = "main";

    /// <summary>Ветка из ввода пользователя: trim, пусто/пробелы — main.</summary>
    public static string NormalizeBranch(string? branch) =>
        string.IsNullOrWhiteSpace(branch) ? DefaultBranch : branch.Trim();

    private const string TokenKey = "gymtracker.token";
    private const string OwnerKey = "gymtracker.owner";
    private const string RepoKey = "gymtracker.repo";
    private const string BranchKey = "gymtracker.branch";

    private readonly IJSRuntime _js;

    public GitHubSettingsStore(IJSRuntime js)
    {
        _js = js;
    }

    public Task<string?> GetTokenAsync() => GetItemAsync(TokenKey);

    public Task SetTokenAsync(string token) => SetItemAsync(TokenKey, token);

    public Task<string?> GetOwnerAsync() => GetItemAsync(OwnerKey);

    public Task SetOwnerAsync(string owner) => SetItemAsync(OwnerKey, owner);

    public Task<string?> GetRepoAsync() => GetItemAsync(RepoKey);

    public Task SetRepoAsync(string repo) => SetItemAsync(RepoKey, repo);

    public Task<string?> GetBranchAsync() => GetItemAsync(BranchKey);

    public Task SetBranchAsync(string branch) => SetItemAsync(BranchKey, branch);

    public Task ClearAsync() => Task.WhenAll(
        RemoveItemAsync(TokenKey),
        RemoveItemAsync(OwnerKey),
        RemoveItemAsync(RepoKey),
        RemoveItemAsync(BranchKey));

    /// <summary>Загрузить все настройки разом; ветка по умолчанию — main.</summary>
    public async Task<GitHubCredentials> LoadAsync()
    {
        var owner = await GetOwnerAsync();
        var repo = await GetRepoAsync();
        var branch = await GetBranchAsync();

        return new GitHubCredentials
        {
            Token = await GetTokenAsync() ?? string.Empty,
            Owner = owner ?? string.Empty,
            Repo = repo ?? string.Empty,
            Branch = NormalizeBranch(branch),
        };
    }

    private async Task<string?> GetItemAsync(string key)
    {
        try
        {
            var value = await _js.InvokeAsync<string?>("localStorage.getItem", key);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (JSException)
        {
            return null; // localStorage недоступен — считаем настройку пустой
        }
    }

    private async Task SetItemAsync(string key, string value)
    {
        try
        {
            await _js.InvokeVoidAsync("localStorage.setItem", key, value);
        }
        catch (JSException)
        {
            // localStorage недоступен — настройка не сохранится между сессиями
        }
    }

    private async Task RemoveItemAsync(string key)
    {
        try
        {
            await _js.InvokeVoidAsync("localStorage.removeItem", key);
        }
        catch (JSException)
        {
            // localStorage недоступен — удалять нечего
        }
    }
}