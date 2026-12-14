namespace GymTracker.Services;

/// <summary>Конфиг приложения из wwwroot/appsettings.json (значения по умолчанию для Настроек).</summary>
public sealed class AppSettings
{
    public GitHubSection? Github { get; set; }
}

public sealed class GitHubSection
{
    public string Owner { get; set; } = string.Empty;

    public string Repo { get; set; } = string.Empty;

    public string Branch { get; set; } = GitHubSettingsStore.DefaultBranch;
}