using System.Text.Json;
using Microsoft.JSInterop;

namespace GymTracker.Services;

/// <summary>
/// Кэш между сессиями: последний успешный результат <c>GitHubClient.ListWorkoutsAsync</c>
/// в localStorage (ключ <c>gymtracker.cache.v1</c>). Страницы при открытии рендерят
/// его сразу (stale-while-revalidate), свежее чтение перезаписывает зеркало —
/// ожидание сети при повторном открытии убирается.
/// Ключ валидации — owner/repo: зеркало другого репозитория не показывается.
/// Битый JSON, чужой репозиторий, недоступный localStorage — «кеша нет» (null),
/// приложение работает как без кеша.
/// </summary>
public sealed class WorkoutCacheStore
{
    private const string CacheKey = "gymtracker.cache.v1";

    private readonly IJSRuntime _js;

    public WorkoutCacheStore(IJSRuntime js) => _js = js;

    /// <summary>
    /// Записать зеркало (best-effort: переполнение квоты или недоступный localStorage —
    /// LocalStorage.SetAsync глотает JSException, кеш просто не обновится).
    /// </summary>
    public Task SaveAsync(string owner, string repo, IReadOnlyList<StoredWorkout> workouts)
    {
        var payload = new CachePayload
        {
            Owner = owner,
            Repo = repo,
            Workouts = workouts.ToList(),
        };
        return LocalStorage.SetAsync(_js, CacheKey, JsonSerializer.Serialize(payload, WorkoutJson.Options));
    }

    /// <summary>Прочитать зеркало для заданного репозитория; не тот репозиторий, битый JSON или ключа нет — null.</summary>
    public async Task<IReadOnlyList<StoredWorkout>?> LoadAsync(string owner, string repo)
    {
        var json = await LocalStorage.GetAsync(_js, CacheKey);
        if (json is null)
        {
            return null;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<CachePayload>(json, WorkoutJson.Options);
            if (payload is null
                || !string.Equals(payload.Owner, owner, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(payload.Repo, repo, StringComparison.OrdinalIgnoreCase))
            {
                return null; // зеркало другого репозитория — не показываем
            }

            // «битый кеш = нет кеша»: "workouts": null или элемент без
            // тренировки/пути уронил бы страницу NRE вне catch (ловятся
            // только Github*-исключения)
            if (payload.Workouts is null
                || payload.Workouts.Any(w => w is null || w.Workout is null || string.IsNullOrEmpty(w.Path)))
            {
                return null;
            }

            return payload.Workouts;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            return null; // битый кеш = «кеша нет»
        }
    }

    /// <summary>Запись кеша: репозиторий (ключ валидации) + список тренировок с путями файлов.</summary>
    internal sealed class CachePayload
    {
        public string Owner { get; set; } = string.Empty;

        public string Repo { get; set; } = string.Empty;

        public List<StoredWorkout> Workouts { get; set; } = new();
    }
}