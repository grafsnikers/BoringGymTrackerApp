using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// WorkoutCacheStore без сети: зеркало последнего успешного ListWorkoutsAsync
/// в localStorage — round-trip, валидация по owner/repo, битый JSON.
/// </summary>
public class WorkoutCacheStoreTests
{
    private const string Owner = "sv";
    private const string Repo = "gym";

    private static (WorkoutCacheStore Store, FakeJsRuntime Js) CreateStore()
    {
        var js = new FakeJsRuntime();
        return (new WorkoutCacheStore(js), js);
    }

    private static IReadOnlyList<StoredWorkout> Sample() =>
    [
        new StoredWorkout(
            new Workout
            {
                Date = new DateTime(2026, 12, 17),
                Exercises =
                [
                    new Exercise
                    {
                        Name = "Жим лежа",
                        Sets = [new WorkoutSet { Weight = 62.5m, Reps = 5 }],
                    },
                ],
            },
            "data/2026-12-17-жим-лежа.json"),
        new StoredWorkout(
            new Workout { Date = new DateTime(2026, 12, 15), Exercises = [] },
            "data/2026-12-15-присед.json"),
    ];

    [Fact]
    public async Task Save_ThenLoad_RoundTrips_WithPathsAndCyrillic()
    {
        var (store, _) = CreateStore();

        await store.SaveAsync(Owner, Repo, Sample());
        var loaded = await store.LoadAsync(Owner, Repo);

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded.Count);
        Assert.Equal("Жим лежа", loaded[0].Workout.Exercises[0].Name);
        Assert.Equal(62.5m, loaded[0].Workout.Exercises[0].Sets[0].Weight);
        Assert.Equal("data/2026-12-17-жим-лежа.json", loaded[0].Path);
        Assert.Equal(new DateTime(2026, 12, 15), loaded[1].Workout.Date);
    }

    [Fact]
    public async Task Load_DifferentRepo_ReturnsNull()
    {
        var (store, _) = CreateStore();
        await store.SaveAsync(Owner, Repo, Sample());

        Assert.Null(await store.LoadAsync(Owner, "other"));
        Assert.Null(await store.LoadAsync("other-owner", Repo));
    }

    [Fact]
    public async Task Load_OwnerRepoCompare_CaseInsensitive()
    {
        var (store, _) = CreateStore();
        await store.SaveAsync(Owner, Repo, Sample());

        var loaded = await store.LoadAsync("SV", "GYM");

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded.Count);
    }

    [Fact]
    public async Task Load_NoKey_ReturnsNull()
    {
        var (store, _) = CreateStore();

        Assert.Null(await store.LoadAsync(Owner, Repo));
    }

    [Theory]
    [InlineData("не json {{{")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"owner\":123}")]
    public async Task Load_CorruptJson_ReturnsNull(string json)
    {
        var (store, js) = CreateStore();
        js.Storage["gymtracker.cache.v1"] = json;

        Assert.Null(await store.LoadAsync(Owner, Repo));
    }

    [Fact]
    public async Task Load_NullElement_ReturnsNull()
    {
        // «битый кеш = нет кеша»: элемент без тренировки/пути не должен дожить до страниц
        var (store, js) = CreateStore();
        js.Storage["gymtracker.cache.v1"] =
            """{"owner":"sv","repo":"gym","workouts":[{"workout":null,"path":"data/a.json"}]}""";
        Assert.Null(await store.LoadAsync(Owner, Repo));

        js.Storage["gymtracker.cache.v1"] = """{"owner":"sv","repo":"gym","workouts":null}""";
        Assert.Null(await store.LoadAsync(Owner, Repo));
    }

    [Fact]
    public async Task Save_EmptyList_LoadsEmpty_NotNull()
    {
        // пустая история — валидное состояние зеркала (все тренировки удалены)
        var (store, _) = CreateStore();

        await store.SaveAsync(Owner, Repo, []);
        var loaded = await store.LoadAsync(Owner, Repo);

        Assert.NotNull(loaded);
        Assert.Empty(loaded);
    }
}