using Microsoft.JSInterop;

namespace GymTracker.Services;

/// <summary>
/// Тонкая обёртка над localStorage через IJSRuntime (тикет 20, дубль S4):
/// единый дом для сторов настроек и темы. Если localStorage недоступен
/// (например, приватный режим), JSException глотается: чтение считается пустым,
/// запись/удаление — best-effort — приложение продолжает работать.
/// </summary>
public static class LocalStorage
{
    /// <summary>Значение по ключу; пустое/пробельное — null; localStorage недоступен — null.</summary>
    public static async Task<string?> GetAsync(IJSRuntime js, string key)
    {
        try
        {
            var value = await js.InvokeAsync<string?>("localStorage.getItem", key);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (JSException)
        {
            return null; // localStorage недоступен — считаем значение пустым
        }
    }

    /// <summary>Записать значение; localStorage недоступен — значение не сохранится между сессиями.</summary>
    public static async Task SetAsync(IJSRuntime js, string key, string value)
    {
        try
        {
            await js.InvokeVoidAsync("localStorage.setItem", key, value);
        }
        catch (JSException)
        {
            // localStorage недоступен — настройка не сохранится между сессиями
        }
    }

    /// <summary>Удалить ключ; localStorage недоступен — удалять нечего.</summary>
    public static async Task RemoveAsync(IJSRuntime js, string key)
    {
        try
        {
            await js.InvokeVoidAsync("localStorage.removeItem", key);
        }
        catch (JSException)
        {
            // localStorage недоступен — удалять нечего
        }
    }
}