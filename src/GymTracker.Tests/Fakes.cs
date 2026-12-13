using System.Net;
using System.Text;
using Microsoft.JSInterop;

namespace GymTracker.Tests;

/// <summary>
/// Заглушка HttpMessageHandler: возвращает фиктивные ответы GitHub API
/// без реальной сети; запоминает все запросы и тела для проверок.
/// </summary>
public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _responder;

    public FakeHttpHandler(params Func<HttpRequestMessage, HttpResponseMessage>[] responders)
    {
        // сценарий зациклен: после исчерпания списка повторяется первый ответ
        _responder = (request, index) => responders[index % responders.Length](request);
    }

    /// <summary>Все отправленные запросы (в порядке отправки).</summary>
    public List<HttpRequestMessage> Requests { get; } = new();

    /// <summary>Тела запросов (null — без тела), параллельно Requests.</summary>
    public List<string?> RequestBodies { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);

        RequestBodies.Add(body);
        Requests.Add(request);
        return _responder(request, Requests.Count - 1);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

/// <summary>Заглушка IJSRuntime: localStorage поверх словаря в памяти.</summary>
public sealed class FakeJsRuntime : IJSRuntime
{
    public Dictionary<string, string> Storage { get; } = new();

    /// <summary>Тема, переданная в gymtracker.applyTheme (null — если не вызывалось).</summary>
    public string? AppliedTheme { get; private set; }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        try
        {
            return ValueTask.FromResult(InvokeCore<TValue>(identifier, args));
        }
        catch (JSException)
        {
            throw; // заглушке глотать нечего — пробрасываем как в реальном interop
        }
    }

    public ValueTask<TValue> InvokeAsync<TValue>(
        string identifier, CancellationToken cancellationToken, object?[]? args)
    {
        try
        {
            return InvokeAsync<TValue>(identifier, args);
        }
        catch (JSException)
        {
            throw;
        }
    }

    private TValue InvokeCore<TValue>(string identifier, object?[]? args)
    {
        var key = args is { Length: > 0 } ? Convert.ToString(args[0]) ?? string.Empty : string.Empty;

        switch (identifier)
        {
            case "localStorage.getItem":
                Storage.TryGetValue(key, out var value);
                return value is null ? default! : (TValue)(object)value!;

            case "localStorage.setItem":
                Storage[key] = Convert.ToString(args?[1]) ?? string.Empty;
                return default!;

            case "localStorage.removeItem":
                Storage.Remove(key);
                return default!;

            case "gymtracker.applyTheme":
                AppliedTheme = Convert.ToString(args?[0]);
                return default!;

            default:
                throw new NotSupportedException($"Неожиданный JS-вызов: {identifier}");
        }
    }
}