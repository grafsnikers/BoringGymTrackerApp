using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>Сериализация модели тренировки: camelCase, ISO-дата, детерминированный round-trip.</summary>
public class WorkoutSerializationTests
{
    private static Workout SampleWorkout() => new()
    {
        Date = new DateTime(2026, 12, 13),
        Exercises =
        [
            new Exercise
            {
                Name = "Bench Press",
                Sets =
                [
                    new WorkoutSet { Weight = 62.5m, Reps = 5 },
                    new WorkoutSet { Weight = 65m, Reps = 3 },
                ],
            },
            new Exercise
            {
                Name = "Жим стоя",
                Sets = [new WorkoutSet { Weight = 20m, Reps = 8 }],
            },
        ],
    };

    [Fact]
    public void Serialize_ПишетCamelCaseIFixedFieldOrder()
    {
        var json = WorkoutJson.Serialize(SampleWorkout());

        Assert.Equal(
            """{"date":"2026-12-13T00:00:00","exercises":[{"name":"Bench Press","sets":[{"weight":62.5,"reps":5},{"weight":65,"reps":3}]},{"name":"Жим стоя","sets":[{"weight":20,"reps":8}]}]}""",
            json);
    }

    [Fact]
    public void Serialize_ПустыеСписки_ЭтоПустыеМассивы()
    {
        var json = WorkoutJson.Serialize(new Workout { Date = new DateTime(2026, 12, 13) });

        Assert.Equal("""{"date":"2026-12-13T00:00:00","exercises":[]}""", json);
    }

    [Fact]
    public void Serialize_Детерминирован()
    {
        var workout = SampleWorkout();

        Assert.Equal(WorkoutJson.Serialize(workout), WorkoutJson.Serialize(workout));
    }

    [Fact]
    public void RoundTrip_СохраняетВсеПоля()
    {
        var original = SampleWorkout();

        var restored = WorkoutJson.Deserialize(WorkoutJson.Serialize(original));

        Assert.NotNull(restored);
        Assert.Equal(original.Date, restored.Date);
        Assert.Equal(2, restored.Exercises.Count);
        Assert.Equal("Bench Press", restored.Exercises[0].Name);
        Assert.Equal(2, restored.Exercises[0].Sets.Count);
        Assert.Equal(62.5m, restored.Exercises[0].Sets[0].Weight);
        Assert.Equal(5, restored.Exercises[0].Sets[0].Reps);
        Assert.Equal(65m, restored.Exercises[0].Sets[1].Weight);
        Assert.Equal(3, restored.Exercises[0].Sets[1].Reps);
        Assert.Equal("Жим стоя", restored.Exercises[1].Name);
        Assert.Equal(20m, restored.Exercises[1].Sets[0].Weight);
        Assert.Equal(8, restored.Exercises[1].Sets[0].Reps);
        // повторный round-trip даёт тот же JSON
        Assert.Equal(WorkoutJson.Serialize(original), WorkoutJson.Serialize(restored));
    }

    [Fact]
    public void RoundTrip_ПустаяТренировка()
    {
        var restored = WorkoutJson.Deserialize(
            """{"date":"2026-12-13T00:00:00","exercises":[]}""");

        Assert.NotNull(restored);
        Assert.Equal(new DateTime(2026, 12, 13), restored.Date);
        Assert.Empty(restored.Exercises);
    }
}