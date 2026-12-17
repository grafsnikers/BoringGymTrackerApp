using GymTracker.Models;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Workout.Clone / Exercise.Clone / CloneSets (тикет 20, дубль S3): единый дом
/// глубокого клонирования. WorkoutAutosaver зовёт Workout.Clone (снимок),
/// /record — CloneSets для упражнения из кэша (тесты Exercise.Clone покрывают
/// сам Exercise.Clone как составную часть Workout.Clone).
/// </summary>
public class WorkoutCloneTests
{
    private static Workout Sample() => new()
    {
        Date = new DateTime(2026, 12, 14),
        Exercises =
        [
            new Exercise
            {
                Name = "Жим лежа",
                Sets = [new WorkoutSet { Weight = 60.5m, Reps = 8 }, new WorkoutSet { Weight = 62.5m, Reps = 5 }],
            },
        ],
    };

    [Fact]
    public void Clone_CopiesValues()
    {
        var source = Sample();

        var clone = source.Clone();

        Assert.Equal(source.Date, clone.Date);
        Assert.Single(clone.Exercises);
        Assert.Equal("Жим лежа", clone.Exercises[0].Name);
        Assert.Equal(2, clone.Exercises[0].Sets.Count);
        Assert.Equal(60.5m, clone.Exercises[0].Sets[0].Weight);
        Assert.Equal(5, clone.Exercises[0].Sets[1].Reps);
    }

    [Fact]
    public void Clone_Deep_MutationsOfOriginalDoNotAffectClone()
    {
        var source = Sample();

        var clone = source.Clone();
        source.Exercises[0].Sets[0].Weight = 99m;
        source.Exercises[0].Sets.Add(new WorkoutSet { Weight = 100m, Reps = 1 });
        source.Exercises.Add(new Exercise { Name = "Присед" });
        source.Date = source.Date.AddDays(1);

        Assert.Equal(60.5m, clone.Exercises[0].Sets[0].Weight);
        Assert.Single(clone.Exercises); // подход и упражнение оригинала в клон не попали
        Assert.Equal(new DateTime(2026, 12, 14), clone.Date);
    }

    [Fact]
    public void Clone_ReturnsNewInstances_NotSameReferences()
    {
        var source = Sample();

        var clone = source.Clone();

        Assert.NotSame(source, clone);
        Assert.NotSame(source.Exercises[0], clone.Exercises[0]);
        Assert.NotSame(source.Exercises[0].Sets[0], clone.Exercises[0].Sets[0]);
    }

    [Fact]
    public void Clone_Exercise_CopiesNameAndSets()
    {
        // /record клонирует одно упражнение сохранённой тренировки (Exercise.Clone)
        var source = Sample().Exercises[0];

        var clone = source.Clone();
        source.Sets[0].Weight = 99m;
        source.Sets.Add(new WorkoutSet { Weight = 100m, Reps = 1 });
        source.Name = "другое";

        Assert.NotSame(source, clone);
        Assert.Equal("Жим лежа", clone.Name);
        Assert.Equal(60.5m, clone.Sets[0].Weight);
        Assert.Equal(2, clone.Sets.Count); // новый подход оригинала в клон не попал
    }

    [Fact]
    public void Clone_Exercise_ReferenceEquality_HoldsInDictionaryKey()
    {
        // Поля ввода /record — словарь с ключом-объектом Exercise (Dictionary<Exercise, …>,
        // тикет 21 S6). Инвариант «клон не склеивается с оригиналом»: Clone
        // создаёт семантически равный, но ОТДЕЛЬНЫЙ объект — если бы Exercise
        // получил value-based Equals/GetHashCode (Name/Sets), словари
        // полей ввода и снимков автосохранения объединили бы исходное
        // упражнение и клон в один ключ, и предзаполнение начинало бы менять
        // объект из кэша GitHubClient.
        var original = Sample().Exercises[0];
        var clone = original.Clone();

        Assert.NotSame(original, clone);
        Assert.Equal(original.Name, clone.Name); // семантически равны…
        Assert.NotEqual(original, clone); // …но не равны как ключи
        Assert.NotEqual(original.GetHashCode(), clone.GetHashCode());

        var byReference = new Dictionary<Exercise, string> { [original] = "оригинал" };
        Assert.False(byReference.ContainsKey(clone)); // клон — отдельный ключ…
        byReference[clone] = "клон";
        Assert.Equal(2, byReference.Count); // …не затёр запись оригинала
        Assert.Equal("оригинал", byReference[original]);

        var setClone = new Exercise { Name = original.Name, Sets = original.CloneSets() };
        Assert.NotEqual(original, setClone); // ручной конструктор так же не склеивается
    }

    [Fact]
    public void Clone_EmptyWorkout_EmptyLists()
    {
        var clone = new Workout { Date = new DateTime(2026, 12, 14) }.Clone();

        Assert.Empty(clone.Exercises);
        Assert.NotSame(new List<Exercise>(), clone.Exercises); // новый список, не общий
    }
}