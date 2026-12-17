using System.Reflection;

namespace GymTracker.Services;

/// <summary>
/// Конфигурация системы error-monitoring. Используется GlitchTip (Sentry-protocol
/// совместимый): клиент — официальный Sentry .NET SDK, сервер — GlitchTip.
/// DSN публичен by design — вшит в клиентское приложение (GitHub Pages);
/// пустая строка = отправка выключена (безопасно для unit-тестов и локального запуска).
/// </summary>
public static class SentryConfig
{
    /// <summary>
    /// DSN проекта GlitchTip (GlitchTip → проект → Settings → Client Keys / DSN),
    /// вид «https://&lt;key&gt;@app.glitchtip.com/&lt;project_id&gt;». Пустая строка — отключить отправку.
    /// </summary>
    public const string Dsn = "https://10d9030104214975afa5a6c7ab633f65@app.glitchtip.com/30764";

    /// <summary>
    /// Метка релиза — видна в GlitchTip для фильтрации событий по версии сборки.
    /// Вшивается на сборке через MSBuild-свойство <c>SentryRelease</c> (AssemblyMetadata):
    /// CI (pages.yml) передаёт короткий SHA коммита, локальная сборка — «gymtracker-poc».
    /// Фолбэк — «gymtracker-poc» (метаданные отсутствуют).
    /// </summary>
    public static string Release { get; } = ResolveRelease();

    private static string ResolveRelease()
    {
        foreach (var attribute in typeof(SentryConfig).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (attribute.Key == "SentryRelease" && !string.IsNullOrWhiteSpace(attribute.Value))
            {
                return attribute.Value;
            }
        }

        return "gymtracker-poc";
    }
}