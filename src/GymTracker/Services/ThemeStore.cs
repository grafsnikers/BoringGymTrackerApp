using Microsoft.JSInterop;

namespace GymTracker.Services;

/// <summary>
/// Тема интерфейса (тёмная/светлая): выбор хранится в localStorage
/// (ключ "gymtracker.theme"), по умолчанию — тёмная. Наружу тема отдаётся как
/// <see cref="Theme"/> (раньше — строка; тикет 21). Применение — data-theme-атрибут
/// на &lt;html&gt; и meta[name="color-scheme"] (нативный UI следует теме)
/// через helper window.gymtracker.applyTheme (определён в index.html; там же
/// тема применяется ранним inline-скриптом до загрузки Blazor, чтобы светлая
/// тема не «вспыхивала» тёмной).
/// Если localStorage недоступен (например, приватный режим), тема
/// просто не сохраняется между сессиями — приложение продолжает работать.
/// </summary>
public sealed class ThemeStore
{
    public const string StorageKey = "gymtracker.theme";

    private readonly IJSRuntime _js;

    public ThemeStore(IJSRuntime js) => _js = js;

    /// <summary>Текущая тема; неизвестное/пустое значение — тёмная по умолчанию.</summary>
    public async Task<Theme> GetAsync() => Parse(await GetItemAsync(StorageKey));

    public async Task SetAsync(Theme theme)
    {
        await SetItemAsync(StorageKey, StorageValue(theme));
        await ApplyAsync(theme);
    }

    /// <summary>Применить тему к документу (data-theme на &lt;html&gt;).</summary>
    public async Task ApplyAsync(Theme theme)
    {
        try
        {
            await _js.InvokeVoidAsync("gymtracker.applyTheme", StorageValue(theme));
        }
        catch (JSException)
        {
            // interop недоступен — документ остаётся с текущей темой
        }
    }

    /// <summary>
    /// Значение в localStorage и аргумент JS-хелпера: имя темы нижним регистром
    /// («dark» / «light») — тот же формат, что зашит в ранний inline-скрипт
    /// index.html и в CSS-селекторы <c>html[data-theme="light"]</c>.
    /// </summary>
    private static string StorageValue(Theme theme) => theme.ToString().ToLowerInvariant();

    /// <summary>Значение из localStorage: неизвестное или пустое — тёмная.</summary>
    private static Theme Parse(string? stored) =>
        Enum.TryParse(stored, ignoreCase: true, out Theme theme) ? theme : Theme.Dark;

    // Обвязка localStorage — общая (тикет 20, дубль S4): Services/LocalStorage.cs
    private Task<string?> GetItemAsync(string key) => LocalStorage.GetAsync(_js, key);

    private Task SetItemAsync(string key, string value) => LocalStorage.SetAsync(_js, key, value);
}