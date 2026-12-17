using System.Text.Json;
using Microsoft.JSInterop;

namespace GymTracker.Services;

/// <summary>
/// События продуктовой аналитики (Umami Cloud, script в index.html). Отправляются
/// через window.umami.track — если скрипт не загрузился (offline, adblock, unit-тесты,
/// interop недоступен), все методы become no-op и ничего не бросают: аналитика
/// никогда не ломает приложение.
///
/// Ограничение Umami: payload ≤ 120 байт (длина строки в байтах) — значения props
/// держим короткими (без имён упражнений и текстов ошибок).
/// </summary>
public sealed class Analytics(IJSRuntime js)
{
    /// <summary>Ключ localStorage для сессионных one-shot'ов (см. TrackOnceAsync).</summary>
    private const string SessionKey = "gymtracker.analytics.session";

    /// <summary>Максимальная длина значения prop (байты UTF-8); длинное — усекаем.</summary>
    private const int MaxPropValueBytes = 20;

    /// <summary>
    /// Событие «один раз на сессию»: дублируем счётчик (например, число сохранённых
    /// тренировок) в localStorage — повторный вызов в той же вкладке no-op.
    /// Сессия = вкладка: при закрытии вкладки ключ сбрасывается, и событие снова
    /// может сработать (счётчик отражает «новые тренировки за сессию», не «всего»).
    /// </summary>
    public async Task TrackOnceAsync(string name, Dictionary<string, string>? props = null)
    {
        try
        {
            var key = await LocalStorage.GetAsync(js, SessionKey);
            if (key is null)
            {
                key = Guid.NewGuid().ToString("N");
                await LocalStorage.SetAsync(js, SessionKey, key);
            }

            var marker = name + ":" + key;
            if (await LocalStorage.GetAsync(js, marker) is not null)
            {
                return;
            }

            await LocalStorage.SetAsync(js, marker, "1");
            await TrackAsync(name, props);
        }
        catch (JSException)
        {
            // localStorage/JS недоступен — one-shot не отправим (и не задвоим)
        }
    }

    /// <summary>Отправить событие в Umami (best-effort: ошибки JS глотаются).</summary>
    public async Task TrackAsync(string name, Dictionary<string, string>? props = null)
    {
        try
        {
            var data = props is null || props.Count == 0
                ? (object?)null
                : props.ToDictionary(kv => kv.Key, kv => (object)Truncate(kv.Value));

            // window.umami?.track(...) — optional chaining: если скрипт Umami ещё не
            // загрузился/не загрузится, выражение просто no-op без исключения
            await js.InvokeVoidAsync("eval", $"window.umami?.track({JsonSerializer.Serialize(name)}, {JsonSerializer.Serialize(data)});");
        }
        catch (JSException)
        {
            // аналитика не должна ломать приложение
        }
    }

    /// <summary>
    /// Усечение значения prop по байтам UTF-8 без разрыва символа: отбрасываем
    /// хвост, пока GetByteCount первых N байт ≤ лимита.
    /// </summary>
    private static string Truncate(string value)
    {
        var chars = value.ToCharArray();
        var len = 0;
        var bytes = 0;
        while (len < chars.Length)
        {
            var charBytes = System.Text.Encoding.UTF8.GetByteCount(new[] { chars[len] });
            if (bytes + charBytes > MaxPropValueBytes)
            {
                break;
            }

            bytes += charBytes;
            len++;
        }

        return len == chars.Length ? value : new string(chars, 0, len);
    }
}