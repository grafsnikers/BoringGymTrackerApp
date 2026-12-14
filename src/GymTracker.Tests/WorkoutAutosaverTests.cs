using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// WorkoutAutosaver без сети: debounce-пакетирование, снимок-копия,
/// ошибка → подход остаётся в очереди и повтор, flush при Dispose.
/// Таймер с коротким debounce (50 мс), ожидание — поллинг состояния.
/// </summary>
public class WorkoutAutosaverTests
{
    private static readonly TimeSpan FastDebounce = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static Workout WorkoutWith(params (decimal Weight, int Reps)[] sets) => new()
    {
        Date = new DateTime(2026, 12, 13),
        Exercises =
        {
            new Exercise { Name = "жим лежа", Sets = sets.Select(s => new WorkoutSet { Weight = s.Weight, Reps = s.Reps }).ToList() },
        },
    };

    /// <summary>Ждёт условия (смена состояния/счётчик) с таймаутом.</summary>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.True(condition(), "Условие не выполнилось за отведённое время.");
    }

    [Fact]
    public async Task BurstOfChanges_SavesOnce_WithLatestSnapshot()
    {
        var saved = new List<Workout>();
        await using var autosaver = new WorkoutAutosaver(w =>
        {
            saved.Add(w);
            return Task.CompletedTask;
        }, FastDebounce);

        // пачка изменений за время debounce → один PUT с последним снимком
        autosaver.NotifyChanged(WorkoutWith((60, 10)));
        autosaver.NotifyChanged(WorkoutWith((60, 10), (60, 8)));
        autosaver.NotifyChanged(WorkoutWith((60, 10), (60, 8), (65, 5)));

        await WaitUntilAsync(() => autosaver.State == SaveState.Saved);

        Assert.Single(saved);
        Assert.Equal(3, saved[0].Exercises[0].Sets.Count);
        Assert.Equal(65, saved[0].Exercises[0].Sets[2].Weight);
    }

    [Fact]
    public async Task StateTransitions_PendingSavingSaved()
    {
        var states = new List<SaveState>();
        await using var autosaver = new WorkoutAutosaver(
            _ => Task.CompletedTask,
            TimeSpan.FromMilliseconds(500)) // окно, чтобы увидеть Pending
        {
        };
        autosaver.StateChanged += () => states.Add(autosaver.State);

        Assert.Equal(SaveState.Idle, autosaver.State);
        autosaver.NotifyChanged(WorkoutWith((60, 10)));
        Assert.Equal(SaveState.Pending, autosaver.State);

        await WaitUntilAsync(() => autosaver.State == SaveState.Saved);

        Assert.Contains(SaveState.Saving, states);
        Assert.Equal(SaveState.Saved, autosaver.State);
        Assert.NotNull(autosaver.LastSavedAt);
        Assert.Null(autosaver.Error);
    }

    [Fact]
    public async Task SnapshotIsCloned_LaterMutationsDoNotAffectSentData()
    {
        Workout? captured = null;
        var tcs = new TaskCompletionSource();
        await using var autosaver = new WorkoutAutosaver(w =>
        {
            captured = w;
            return tcs.Task; // «сеть» висит до ручного завершения
        }, TimeSpan.FromMilliseconds(10));

        var workout = WorkoutWith((60, 10));
        autosaver.NotifyChanged(workout);
        await WaitUntilAsync(() => captured is not null);

        // исходный workout мутируется, пока снимок «в полёте»
        workout.Exercises[0].Sets.Add(new WorkoutSet { Weight = 100, Reps = 1 });

        tcs.SetResult();
        await WaitUntilAsync(() => autosaver.State == SaveState.Saved);

        Assert.Single(captured!.Exercises[0].Sets);
        Assert.Equal(60, captured.Exercises[0].Sets[0].Weight);
    }

    [Fact]
    public async Task SaveFailure_KeepsSetQueued_RetrySucceeds()
    {
        var saved = new List<Workout>();
        var fail = true;
        await using var autosaver = new WorkoutAutosaver(w =>
        {
            if (fail)
            {
                throw new GithubNetworkException("Нет связи с GitHub: проверьте интернет-соединение.");
            }

            saved.Add(w);
            return Task.CompletedTask;
        }, FastDebounce);

        autosaver.NotifyChanged(WorkoutWith((60, 10)));
        await WaitUntilAsync(() => autosaver.State == SaveState.Error);

        // ввод не сломан: снимок остался в очереди, сообщение ошибки — из исключения
        Assert.Equal("Нет связи с GitHub: проверьте интернет-соединение.", autosaver.Error);
        Assert.Empty(saved);

        fail = false;
        await autosaver.SaveNowAsync();

        Assert.Equal(SaveState.Saved, autosaver.State);
        Assert.Null(autosaver.Error);
        Assert.Single(saved);
        Assert.Single(saved[0].Exercises[0].Sets);
    }

    [Fact]
    public async Task NewChangeAfterError_ReschedulesRetry()
    {
        var saved = new List<Workout>();
        var fail = true;
        await using var autosaver = new WorkoutAutosaver(w =>
        {
            if (fail)
            {
                throw new GithubApiException("GitHub отклонил запрос (403).", 403);
            }

            saved.Add(w);
            return Task.CompletedTask;
        }, FastDebounce);

        autosaver.NotifyChanged(WorkoutWith((60, 10)));
        await WaitUntilAsync(() => autosaver.State == SaveState.Error);

        // новое изменение (следующий подход) автоматически повторяет отправку
        fail = false;
        autosaver.NotifyChanged(WorkoutWith((60, 10), (60, 8)));
        await WaitUntilAsync(() => autosaver.State == SaveState.Saved);

        Assert.Single(saved);
        Assert.Equal(2, saved[0].Exercises[0].Sets.Count);
    }

    [Fact]
    public async Task ChangeDuringSave_SavedAgain_AfterCurrentSave()
    {
        var saved = new List<Workout>();
        var gate = new TaskCompletionSource();
        var firstEntered = new TaskCompletionSource();
        var isFirst = true;

        await using var autosaver = new WorkoutAutosaver(w =>
        {
            saved.Add(w);
            if (!isFirst)
            {
                return Task.CompletedTask;
            }

            isFirst = false;
            firstEntered.SetResult();
            return gate.Task; // первый PUT «висит»
        }, TimeSpan.FromMilliseconds(10));

        autosaver.NotifyChanged(WorkoutWith((60, 10)));
        await WaitUntilAsync(() => firstEntered.Task.IsCompleted);

        // изменение во время PUT переживёт текущее сохранение
        autosaver.NotifyChanged(WorkoutWith((60, 10), (65, 5)));
        gate.SetResult();

        await WaitUntilAsync(() => saved.Count == 2);
        Assert.Equal(SaveState.Saved, autosaver.State);
        Assert.Equal(2, saved[1].Exercises[0].Sets.Count);
    }

    [Fact]
    public async Task Dispose_FlushesPendingChanges()
    {
        var saved = new List<Workout>();
        var autosaver = new WorkoutAutosaver(w =>
        {
            saved.Add(w);
            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(60_000)); // debounce длинный — flush обязан обойти таймер

        autosaver.NotifyChanged(WorkoutWith((60, 10)));
        await autosaver.DisposeAsync();

        Assert.Single(saved);
        Assert.Single(saved[0].Exercises[0].Sets);
    }

    [Fact]
    public void DefaultDebounce_IsTwoSeconds()
    {
        // Тикет 19 (P7): «debounce 2 с» — требование тикета 03, а не деталь реализации.
        // Механику таймера покрывают FastDebounce-тесты выше; здесь фиксируется
        // именно дефолт, который получает прод без явного debounce.
        Assert.Equal(TimeSpan.FromSeconds(2), WorkoutAutosaver.DefaultDebounce);
    }

    [Fact]
    public async Task Dispose_SwallowsSaveError()
    {
        var autosaver = new WorkoutAutosaver(
            _ => throw new GithubNotConfiguredException("Токен GitHub не задан."),
            TimeSpan.FromMilliseconds(60_000));

        autosaver.NotifyChanged(WorkoutWith((60, 10)));
        await autosaver.DisposeAsync(); // без исключения — экран уже закрыт
    }
}