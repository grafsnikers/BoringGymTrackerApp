using GymTracker.Services;
using Sentry;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Чистая логика классификации <see cref="ErrorReporter"/> + смоун «не бросает,
/// когда Sentry не инициализирован» (в тестах Dsn пуст → SentrySdk.IsEnabled == false).
/// </summary>
public class ErrorReporterTests
{
    [Fact]
    public void IsReportable_Unexpected_IsTrue() =>
        Assert.True(ErrorReporter.IsReportable(new GithubAuthException("token")));

    [Fact]
    public void IsReportable_NotConfigured_IsFalse() =>
        Assert.False(ErrorReporter.IsReportable(new GithubNotConfiguredException("нет токена")));

    [Fact]
    public void IsReportable_NotFound_IsFalse() =>
        Assert.False(ErrorReporter.IsReportable(new GithubNotFoundException("404")));

    [Fact]
    public void LevelFor_TransientConditions_AreWarning()
    {
        Assert.Equal(SentryLevel.Warning, ErrorReporter.LevelFor(new GithubNetworkException("offline")));
        Assert.Equal(SentryLevel.Warning, ErrorReporter.LevelFor(new GithubRateLimitException("limit", 0, null)));
        Assert.Equal(SentryLevel.Warning, ErrorReporter.LevelFor(new GithubThrottledException("throttled", 429, null)));
    }

    [Fact]
    public void LevelFor_RealErrors_AreError()
    {
        Assert.Equal(SentryLevel.Error, ErrorReporter.LevelFor(new GithubAuthException("token")));
        Assert.Equal(SentryLevel.Error, ErrorReporter.LevelFor(new GithubConflictException("409")));
        Assert.Equal(SentryLevel.Error, ErrorReporter.LevelFor(new InvalidOperationException("boom")));
    }

    [Theory]
    [InlineData("auth")]
    [InlineData("ratelimit")]
    [InlineData("throttled")]
    [InlineData("conflict")]
    [InlineData("notfound")]
    [InlineData("notconfigured")]
    [InlineData("network")]
    [InlineData("other")]
    public void GithubErrorKind_KnownTypes(string expected)
    {
        Exception exception = expected switch
        {
            "auth" => new GithubAuthException("token"),
            "ratelimit" => new GithubRateLimitException("limit", 0, null),
            "throttled" => new GithubThrottledException("throttled", 429, null),
            "conflict" => new GithubConflictException("409"),
            "notfound" => new GithubNotFoundException("404"),
            "notconfigured" => new GithubNotConfiguredException("нет токена"),
            "network" => new GithubNetworkException("offline"),
            _ => new InvalidOperationException("boom"),
        };
        Assert.Equal(expected, ErrorReporter.GithubErrorKind(exception));
    }

    [Fact]
    public void GithubErrorKind_GenericApiException_FallsBackToApi() =>
        Assert.Equal("api", ErrorReporter.GithubErrorKind(new GithubApiException("500", 500)));

    [Fact]
    public void Release_ResolvesFromBuildMetadata() =>
        // Связка MSBuild SentryRelease → AssemblyMetadata → SentryConfig.Release:
        // локальная сборка — gymtracker-poc, CI — gymtracker-poc-<sha>; фолбэк тот же.
        Assert.StartsWith("gymtracker-poc", SentryConfig.Release);

    [Fact]
    public void Report_WhenSentryDisabled_DoesNotThrow()
    {
        // Sentry не инициализирован (Dsn пуст) — Report обязан быть no-op.
        ErrorReporter.Report(new GithubAuthException("token"));
        ErrorReporter.Report(new GithubNetworkException("offline"));
        ErrorReporter.Report(new GithubNotConfiguredException("нет токена")); // skip-ветка
        ErrorReporter.Report(new InvalidOperationException("boom"));
        Assert.False(SentrySdk.IsEnabled);
    }
}