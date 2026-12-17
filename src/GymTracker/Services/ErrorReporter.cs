using Sentry;

namespace GymTracker.Services;

/// <summary>
/// Единая точка отправки ошибок в Sentry. Без инициализации (пустой DSN / unit-тесты)
/// <see cref="SentrySdk.IsEnabled"/> == false — все методы становятся no-op и ничего
/// не бросают. Классификация GitHub-ошибок (уровень + список «ожидаемых») живёт здесь,
/// чтобы GitHubClient и автосейвер звали один и тот же код.
/// Параллельно тип ошибки уходит в продуктовую аналитику (Umami, событие github_error —
/// <see cref="GithubErrorKind"/>): в Sentry попадают только «неожиданные» ветки,
/// а в аналитике виден весь срез ошибок, включая «ожидаемые» (404, нет токена).
/// </summary>
public static class ErrorReporter
{
    private static Func<IServiceProvider, Analytics>? _resolve;

    private static IServiceProvider? _services;

    /// <summary>
    /// Аналитика для события github_error (резолвится из DI лениво); не настроено
    /// (unit-тесты) — no-op. Вызывается из Program.cs.
    /// </summary>
    public static void Configure(Func<IServiceProvider, Analytics> resolver) => _resolve = resolver;

    /// <summary>Контейнер DI (строится один раз в Program.cs); до построения — no-op.</summary>
    public static void SetServices(IServiceProvider services) => _services = services;

    private static Analytics? AnalyticsOrNull
    {
        get
        {
            try
            {
                return _services is not null ? _resolve?.Invoke(_services) : null;
            }
            catch (Exception)
            {
                // контейнер недоступен (тесты) — аналитика не нужна
                return null;
            }
        }
    }

    /// <summary>
    /// Отправить исключение в Sentry (если SDK инициализирован). «Ожидаемые» ветки UI
    /// не репортятся: GitHub не настроен (нет токена/репо) и 404 (пустой репозиторий /
    /// нет файла) — это не сбои, а нормальные состояния, которые пользователь видит сам.
    /// </summary>
    public static void Report(Exception exception, string source = "github")
    {
        // аналитика (Umami) видит ВСЕ ошибки GitHub — в Sentry идут только reportable;
        // fire-and-forget: TrackAsync best-effort (JSException глотает внутри),
        // синхронного моста в WASM нет — await здесь негде взять
        AnalyticsOrNull?.TrackAsync("github_error",
            new Dictionary<string, string> { ["kind"] = GithubErrorKind(exception) });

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

    /// <summary>
    /// Короткий код типа ошибки GitHub для аналитики (событие github_error,
    /// prop kind): «auth», «ratelimit», «network» и т.п. — значения ≤ 20 байт
    /// (лимит payload Umami 120 байт), поэтому только короткий slug.
    /// </summary>
    public static string GithubErrorKind(Exception exception) => exception switch
    {
        GithubAuthException => "auth",
        GithubRateLimitException => "ratelimit",
        GithubThrottledException => "throttled",
        GithubConflictException => "conflict",
        GithubNotFoundException => "notfound",
        GithubNotConfiguredException => "notconfigured",
        GithubNetworkException => "network",
        GithubApiException => "api",
        _ => "other",
    };
}