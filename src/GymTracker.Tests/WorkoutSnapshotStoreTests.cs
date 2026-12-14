using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Чистая логика снапшотов истории: sha-сверка манифеста с листингом каталога,
/// решение о пересборке (порог, удаления), детерминированная сборка снапшота
/// и round-trip сериализации. Без сети.
/// </summary>
public class WorkoutSnapshotStoreTests
{
    private const string P1 = "data/2026-12-01-a.json";
    private const string P2 = "data/2026-12-02-b.json";
    private const string P3 = "data/2026-12-03-c.json";

    private static Workout Sample(int day) => new()
    {
        Date = new DateTime(2026, 12, day),
        Exercises =
        [
            new Exercise { Name = "Жим лежа", Sets = [new WorkoutSet { Weight = 60.5m, Reps = 5 }] },
        ],
    };

    private static WorkoutSnapshotStore.FileEntry File(string path, string sha) => new(path, sha);

    private static WorkoutSnapshot SnapshotOf(params (string Path, string Sha, Workout Workout)[] entries) =>
        WorkoutSnapshotStore.BuildSnapshot(
            entries
                .Select(e => new WorkoutSnapshotStore.SnapshotEntry(e.Path, e.Sha, e.Workout))
                .ToList());

    // ---- Reconcile ----

    [Fact]
    public void Reconcile_NoSnapshot_EverythingToFetch()
    {
        var result = WorkoutSnapshotStore.Reconcile([File(P1, "s1"), File(P2, "s2")], null);

        Assert.Empty(result.Known);
        Assert.Equal([P1, P2], result.PathsToFetch); // прежний путь N+1
    }

    [Fact]
    public void Reconcile_AllShasMatch_AllFromSnapshot()
    {
        var w1 = Sample(1);
        var w2 = Sample(2);
        var snapshot = SnapshotOf((P1, "s1", w1), (P2, "s2", w2));

        var result = WorkoutSnapshotStore.Reconcile([File(P1, "s1"), File(P2, "s2")], snapshot);

        Assert.Empty(result.PathsToFetch);
        Assert.Equal(2, result.Known.Count);
        Assert.Same(w1, result.Known[0].Workout); // порядок — как в листинге
        Assert.Same(w2, result.Known[1].Workout);
    }

    [Fact]
    public void Reconcile_ShaDiffers_OnlyThatFileToFetch()
    {
        var w1 = Sample(1);
        var w2 = Sample(2);
        var snapshot = SnapshotOf((P1, "s1", w1), (P2, "s2", w2));

        var result = WorkoutSnapshotStore.Reconcile([File(P1, "s1"), File(P2, "changed")], snapshot);

        Assert.Single(result.Known);
        Assert.Same(w1, result.Known[0].Workout);
        Assert.Equal([P2], result.PathsToFetch); // изменённый — читаем заново
    }

    [Fact]
    public void Reconcile_NewFileNotInManifest_ToFetch()
    {
        var w1 = Sample(1);
        var snapshot = SnapshotOf((P1, "s1", w1));

        var result = WorkoutSnapshotStore.Reconcile([File(P1, "s1"), File(P3, "s3")], snapshot);

        Assert.Single(result.Known);
        Assert.Equal([P3], result.PathsToFetch);
    }

    [Fact]
    public void Reconcile_ManifestFileMissingFromListing_SilentlySkipped()
    {
        var w1 = Sample(1);
        var snapshot = SnapshotOf((P1, "s1", w1), (P2, "s2", Sample(2)));

        // P2 удалён из репозитория: в листинге его нет — просто пропускаем
        var result = WorkoutSnapshotStore.Reconcile([File(P1, "s1")], snapshot);

        Assert.Single(result.Known);
        Assert.Empty(result.PathsToFetch);
    }

    [Fact]
    public void Reconcile_InconsistentSnapshot_FullFallback()
    {
        var snapshot = SnapshotOf((P1, "s1", Sample(1)));
        snapshot.Count = 99; // рассогласование count/workouts/manifest

        var result = WorkoutSnapshotStore.Reconcile([File(P1, "s1")], snapshot);

        Assert.Empty(result.Known);
        Assert.Equal([P1], result.PathsToFetch);
    }

    [Fact]
    public void Reconcile_NullCollections_FullFallback()
    {
        var snapshot = new WorkoutSnapshot { Count = 1, Workouts = null!, Manifest = null! };

        var result = WorkoutSnapshotStore.Reconcile([File(P1, "s1")], snapshot);

        Assert.Empty(result.Known);
        Assert.Equal([P1], result.PathsToFetch);
    }

    // ---- NeedsRebuild ----

    [Fact]
    public void NeedsRebuild_NoSnapshot_OnlyWhenFilesReachThreshold()
    {
        Assert.False(WorkoutSnapshotStore.NeedsRebuild(0, null)); // нечего снапшотить
        Assert.False(WorkoutSnapshotStore.NeedsRebuild(4, null)); // снапшот 4 файлов бессмысленен
        Assert.True(WorkoutSnapshotStore.NeedsRebuild(5, null));
    }

    [Fact]
    public void NeedsRebuild_DriftBelowThreshold_False()
    {
        var snapshot = SnapshotOf((P1, "s1", Sample(1))); // count = 1

        Assert.False(WorkoutSnapshotStore.NeedsRebuild(5, snapshot)); // отставание 4 < 5
    }

    [Fact]
    public void NeedsRebuild_DriftAtThreshold_True()
    {
        var snapshot = SnapshotOf((P1, "s1", Sample(1))); // count = 1

        Assert.True(WorkoutSnapshotStore.NeedsRebuild(6, snapshot)); // отставание ровно 5
    }

    [Fact]
    public void NeedsRebuild_Deletions_TriggerRebuildToo()
    {
        var entries = Enumerable.Range(1, 30)
            .Select(i => ($"data/2026-11-{i:02}-ex.json", $"s{i}", Sample(1)))
            .ToArray();
        var snapshot = SnapshotOf(entries); // count = 30

        Assert.True(WorkoutSnapshotStore.NeedsRebuild(5, snapshot)); // удалений 25 ≥ порога
        Assert.True(WorkoutSnapshotStore.NeedsRebuild(25, snapshot)); // удаления ровно 5 = порог
        Assert.False(WorkoutSnapshotStore.NeedsRebuild(27, snapshot)); // удаления 3 < порога
        Assert.False(WorkoutSnapshotStore.NeedsRebuild(30, snapshot)); // без изменений
    }

    // ---- BuildSnapshot ----

    [Fact]
    public void BuildSnapshot_SortsManifestOrdinal_WorkoutsPairByKeyOrder()
    {
        var w1 = Sample(1);
        var w2 = Sample(2);
        var w3 = Sample(3);

        // вход заведомо вперемешку
        var snapshot = WorkoutSnapshotStore.BuildSnapshot(
        [
            new WorkoutSnapshotStore.SnapshotEntry(P3, "s3", w3),
            new WorkoutSnapshotStore.SnapshotEntry(P1, "s1", w1),
            new WorkoutSnapshotStore.SnapshotEntry(P2, "s2", w2),
        ]);

        Assert.Equal(3, snapshot.Count);
        Assert.Equal([P1, P2, P3], snapshot.Manifest.Keys.ToList()); // сортировка Ordinal
        Assert.Same(w1, snapshot.Workouts[0]); // инвариант: Workouts[i] ↔ i-й ключ манифеста
        Assert.Same(w2, snapshot.Workouts[1]);
        Assert.Same(w3, snapshot.Workouts[2]);
    }

    [Fact]
    public void BuildSnapshot_Deterministic_IndependentOfInputOrder()
    {
        var entries = new[]
        {
            new WorkoutSnapshotStore.SnapshotEntry(P1, "s1", Sample(1)),
            new WorkoutSnapshotStore.SnapshotEntry(P2, "s2", Sample(2)),
            new WorkoutSnapshotStore.SnapshotEntry(P3, "s3", Sample(3)),
        };

        var shuffled = new[] { entries[2], entries[0], entries[1] };

        Assert.Equal(
            WorkoutSnapshotJson.Serialize(WorkoutSnapshotStore.BuildSnapshot(entries)),
            WorkoutSnapshotJson.Serialize(WorkoutSnapshotStore.BuildSnapshot(shuffled)));
    }

    // ---- Сериализация ----

    [Fact]
    public void Snapshot_JsonRoundTrip_ByteIdentical()
    {
        var snapshot = SnapshotOf(
            (P1, "s1", Sample(1)),
            (P2, "s2", Sample(2)),
            (P3, "s3", Sample(3)));

        var json = WorkoutSnapshotJson.Serialize(snapshot);
        var restored = WorkoutSnapshotJson.Deserialize(json);

        Assert.NotNull(restored);
        Assert.Equal(json, WorkoutSnapshotJson.Serialize(restored!));
        Assert.Contains("Жим лежа", json); // кириллица без \uXXXX-экранирования
        Assert.Equal(3, restored!.Count);
    }

    [Fact]
    public void Snapshot_Deserialize_Garbage_ReturnsNull()
    {
        Assert.Null(WorkoutSnapshotJson.Deserialize("это не json"));
    }

    [Fact]
    public void Snapshot_Deserialize_EmptyObject_EmptySnapshot()
    {
        var snapshot = WorkoutSnapshotJson.Deserialize("{}");

        Assert.NotNull(snapshot);
        Assert.Equal(0, snapshot!.Count);
        Assert.Empty(snapshot.Workouts);
        Assert.Empty(snapshot.Manifest);
    }
}