namespace GymTracker.Services;

/// <summary>
/// Конфигурация Sentry (ошибка-мониторинг). DSN публичен by design — вшит в
/// клиентское приложение (GitHub Pages); пустая строка = Sentry выключен, ошибки
/// никуда не уходят (безопасно для unit-тестов и локального запуска без аккаунта).
/// </summary>
public static class SentryConfig
{
    /// <summary>
    /// DSN проекта Sentry (Sentry → Projects → [проект] → Client Keys (DSN),
    /// вид «https://…@o….ingest.sentry.io/…»). Вставьте значение и закоммитьте;
    /// оставьте пустым, чтобы отключить отправку.
    /// </summary>
    public const string Dsn = "";

    /// <summary>Метка релиза — видна в Sentry для фильтрации событий по версии.</summary>
    public const string Release = "gymtracker-poc";
}