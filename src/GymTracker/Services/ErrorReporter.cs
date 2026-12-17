using Sentry;

namespace GymTracker.Services;

/// <summary>
/// Единая точка отправки ошибок в Sentry. Без инициализации (пустой DSN / unit-тесты)
/// <see cref="SentrySdk.IsEnabled"/> == false — все методы становятся no-op и ничего
/// не бросают. Классификация GitHub-ошибок (уровень + список «ожидаемых») живёт здесь,
/// чтобы GitHubClient и автосейвер звали один и тот же код.
/// </summary>
public static class ErrorReporter
{
    /// <summary>
    /// Отправить исключение в Sentry (если SDK инициализирован). «Ожидаемые» ветки UI
    /// не репортятся: GitHub не настроен (нет токена/репо) и 404 (пустой репозиторий /
    /// нет файла) — это не сбои, а нормальные состояния, которые пользователь видит сам.
    /// </summary>
    public static void Report(Exception exception, string source = "github")
    {
        if (!SentrySdk.IsEnabled || !IsReportable(exception))
        {
            return;
        }

        SentrySdk.CaptureEvent(
            new SentryEvent(exception) { Level = LevelFor(exception) },
            scope => scope.SetTag("source", source));
    }

    /// <summary>Репортится ли такое исключение (false — «ожидаемая» ветка UI).</summary>
    public static bool IsReportable(Exception exception) =>
        exception is not (GithubNotConfiguredException or GithubNotFoundException);

    /// <summary>
    /// Уровень события: временные/сетевые условия (offline, rate limit, троттлинг) —
    /// Warning; остальные ошибки GitHub и незапланированные исключения — Error.
    /// </summary>
    public static SentryLevel LevelFor(Exception exception) =>
        exception is GithubNetworkException or GithubRateLimitException or GithubThrottledException
            ? SentryLevel.Warning
            : SentryLevel.Error;
}