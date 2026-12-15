namespace GymTracker.Services;

/// <summary>Базовая ошибка GitHub API (HTTP-ответ с неуспешным статусом).</summary>
public class GithubApiException : Exception
{
    public GithubApiException(string message, int statusCode)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}

/// <summary>GitHub не настроен: нет токена или не задан репозиторий.</summary>
public sealed class GithubNotConfiguredException : Exception
{
    public GithubNotConfiguredException(string message)
        : base(message)
    {
    }
}

/// <summary>401: PAT невалидный или отозван.</summary>
public sealed class GithubAuthException : GithubApiException
{
    public GithubAuthException(string message)
        : base(message, 401)
    {
    }
}

/// <summary>403 + X-RateLimit-Remaining: 0 — превышен лимит запросов (5000/час).</summary>
public sealed class GithubRateLimitException : GithubApiException
{
    public GithubRateLimitException(string message, int? remaining, DateTimeOffset? resetAt)
        : base(message, 403)
    {
        Remaining = remaining;
        ResetAt = resetAt;
    }

    /// <summary>Остаток запросов в текущем окне (0), если известен из заголовков.</summary>
    public int? Remaining { get; }

    /// <summary>Момент сброса лимита, если известен из заголовков.</summary>
    public DateTimeOffset? ResetAt { get; }
}

/// <summary>
/// Временный троттлинг GitHub: 429, secondary rate limit или abuse detection.
/// В отличие от <see cref="GithubRateLimitException"/> проходит через минуты и
/// не связано с часовым окном в 5000 запросов.
/// </summary>
public sealed class GithubThrottledException : GithubApiException
{
    public GithubThrottledException(string message, int statusCode, DateTimeOffset? retryAt)
        : base(message, statusCode)
    {
        RetryAt = retryAt;
    }

    /// <summary>Когда повторить запрос, если GitHub прислал Retry-After.</summary>
    public DateTimeOffset? RetryAt { get; }
}

/// <summary>404: репозиторий, файл или ресурс не найдены.</summary>
public sealed class GithubNotFoundException : GithubApiException
{
    public GithubNotFoundException(string message)
        : base(message, 404)
    {
    }
}

/// <summary>409: sha-конфликт сохраняется после исчерпания повторов.</summary>
public sealed class GithubConflictException : GithubApiException
{
    public GithubConflictException(string message)
        : base(message, 409)
    {
    }
}

/// <summary>Сетевая ошибка: сети нет или GitHub недоступен.</summary>
public sealed class GithubNetworkException : Exception
{
    public GithubNetworkException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}