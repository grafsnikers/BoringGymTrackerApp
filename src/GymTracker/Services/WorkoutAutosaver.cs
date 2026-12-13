using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>Состояние автосохранения тренировки (индикатор на экране записи).</summary>
public enum SaveState
{
    /// <summary>Изменений не было.</summary>
    Idle,

    /// <summary>Есть несохранённые изменения, ждёт debounce-таймер.</summary>
    Pending,

    /// <summary>PUT в GitHub выполняется.</summary>
    Saving,

    /// <summary>Последний снимок сохранён.</summary>
    Saved,

    /// <summary>Сохранение упало: снимок остаётся в очереди, ждёт повтора.</summary>
    Error,
}

/// <summary>
/// Очередь автосохранения тренировки: debounce (пачка быстрых изменений → один
/// снимок), повтор при ошибке (подход остаётся локально — ввод не ломается),
/// сериализация сохранений и flush при Dispose (уход с экрана не теряет данные).
/// Логика чистая — тестируется без сети через подставную функцию сохранения.
/// </summary>
public sealed class WorkoutAutosaver : IAsyncDisposable
{
    public static readonly TimeSpan DefaultDebounce = TimeSpan.FromSeconds(2);

    private readonly Func<Workout, Task> _saveAsync;
    private readonly TimeSpan _debounce;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Последний снимок, ожидающий отправки (null — очередь пуста).</summary>
    private Workout? _dirty;

    private CancellationTokenSource? _timerCts;

    public SaveState State { get; private set; } = SaveState.Idle;

    /// <summary>Сообщение последней ошибки сохранения (для индикатора и кнопки «Повторить»).</summary>
    public string? Error { get; private set; }

    /// <summary>Момент последнего успешного сохранения.</summary>
    public DateTimeOffset? LastSavedAt { get; private set; }

    public event Action? StateChanged;

    public WorkoutAutosaver(Func<Workout, Task> saveAsync, TimeSpan? debounce = null)
    {
        _saveAsync = saveAsync;
        _debounce = debounce ?? DefaultDebounce;
    }

    /// <summary>
    /// Зафиксировать изменение: отменяет прежний debounce-таймер и через интервал
    /// debounce отправляет снимок. Снимок копируется — дальнейшие мутации
    /// оригинала (ввод следующего подхода) не влияют на отправку.
    /// </summary>
    public void NotifyChanged(Workout snapshot)
    {
        _dirty = Clone(snapshot);
        if (State != SaveState.Error)
        {
            Error = null;
        }

        SetState(SaveState.Pending);

        _timerCts?.Cancel();
        var cts = new CancellationTokenSource();
        _timerCts = cts;
        _ = RunDebouncedAsync(cts.Token);
    }

    /// <summary>Сохранить немедленно, не дожидаясь debounce (кнопка «Повторить», flush).</summary>
    public Task SaveNowAsync()
    {
        _timerCts?.Cancel();
        return RunSaveLoopAsync();
    }

    private async Task RunDebouncedAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(_debounce, token);
        }
        catch (OperationCanceledException)
        {
            return; // пришло новое изменение — новый таймер всё подхватит
        }

        await RunSaveLoopAsync();
    }

    /// <summary>
    /// Основной цикл: пока очередь не пуста — отправляет последний снимок.
    /// Изменения, пришедшие во время PUT, переживут этот проход (следующая итерация).
    /// При ошибке снимок возвращается в очередь — состояние Error, повтор вручную
    /// (SaveNowAsync) или новым изменением.
    /// </summary>
    private async Task RunSaveLoopAsync()
    {
        await _gate.WaitAsync();
        try
        {
            while (_dirty is not null)
            {
                var snapshot = _dirty;
                _dirty = null;
                SetState(SaveState.Saving);

                try
                {
                    await _saveAsync(snapshot);
                    LastSavedAt = DateTimeOffset.Now;
                    Error = null;
                    SetState(_dirty is null ? SaveState.Saved : SaveState.Pending);
                }
                catch (Exception ex)
                {
                    // подход остаётся локально: возвращаем снимок в очередь
                    _dirty ??= snapshot;
                    Error = ex.Message;
                    SetState(SaveState.Error);
                    return;
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Flush несохранённых изменений при уходе с экрана (best effort):
    /// ошибка сохранения здесь не пробрасываем — экран уже закрыт.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        _timerCts?.Cancel();

        try
        {
            await RunSaveLoopAsync();
        }
        catch (Exception ex) when (ex is GithubApiException or GithubNetworkException
            or GithubNotConfiguredException)
        {
            // данных уже не спасти (экран закрыт) — глотаем ради flush-семантики
        }

        _gate.Dispose();
        _timerCts?.Dispose();
    }

    private static Workout Clone(Workout workout) => new()
    {
        Date = workout.Date,
        Exercises = workout.Exercises
            .Select(e => new Exercise
            {
                Name = e.Name,
                Sets = e.Sets
                    .Select(s => new WorkoutSet { Weight = s.Weight, Reps = s.Reps })
                    .ToList(),
            })
            .ToList(),
    };

    private void SetState(SaveState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke();
    }
}