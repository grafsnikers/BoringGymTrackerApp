using Microsoft.JSInterop;

namespace GymTracker.Services;

/// <summary>
/// Тема интерфейса (тёмная/светлая): выбор хранится в localStorage
/// (ключ "gymtracker.theme"), по умолчанию — тёмная. Применение —
/// data-theme-атрибут на &lt;html&gt; через helper window.gymtracker.applyTheme
/// (определён в index.html; там же тема применяется ранним inline-скриптом
/// до загрузки Blazor, чтобы светлая тема не «вспыхивала» тёмной).
/// Если localStorage недоступен (например, приватный режим), тема
/// просто не сохраняется между сессиями — приложение продолжает работать.
/// </summary>
public sealed class ThemeStore
{
    public const string Dark = "dark";
    public const string Light = "light";

    public const string StorageKey = "gymtracker.theme";

    private readonly IJSRuntime _js;

    public ThemeStore(IJSRuntime js) => _js = js;

    /// <summary>Текущая тема; неизвестное/пустое значение — тёмная по умолчанию.</summary>
    public async Task<string> GetAsync()
    {
        var stored = await GetItemAsync(StorageKey);
        return stored switch
        {
            Light => Light,
            Dark => Dark,
            _ => Dark,
        };
    }

    public async Task SetAsync(string theme)
    {
        var value = theme switch
        {
            Light => Light,
            Dark => Dark,
            _ => Dark,
        };

        await SetItemAsync(StorageKey, value);
        await ApplyAsync(value);
    }

    /// <summary>Применить тему к документу (data-theme на &lt;html&gt;).</summary>
    public async Task ApplyAsync(string theme)
    {
        try
        {
            await _js.InvokeVoidAsync("gymtracker.applyTheme", theme);
        }
        catch (JSException)
        {
            // interop недоступен — документ остаётся с текущей темой
        }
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
            return null; // localStorage недоступен — тема по умолчанию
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
            // localStorage недоступен — выбор не сохранится между сессиями
        }
    }
}