using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// ExerciseHistory без сети: список упражнений (объединение имён без учёта
/// регистра, счётчики, последняя дата) и хронология подходов по упражнению.
/// </summary>
public class ExerciseHistoryTests
{
    private static Workout Workout(DateTime date, params (string Name, (decimal Weight, int Reps)[] Sets)[] exercises) =>
        new()
        {
            Date = date,
            Exercises = exercises
                .Select(e => new Exercise
                {
                    Name = e.Name,
                    Sets = e.Sets.Select(s => new WorkoutSet { Weight = s.Weight, Reps = s.Reps }).ToList(),
                })
                .ToList(),
        };

    private static readonly Workout Old = Workout(
        new DateTime(2026, 11, 1),
        ("жим лежа", [(60m, 8), (60m, 8)]),
        ("присед", [(80m, 5)]));

    private static readonly Workout New = Workout(
        new DateTime(2026, 12, 10),
        ("Жим лежа", [(70m, 5)]),
        ("тяга", [(100m, 3), (100m, 3), (100m, 2)]));

    [Fact]
    public void ListExercises_Empty_ReturnsEmpty()
    {
        Assert.Empty(ExerciseHistory.ListExercises([]));
    }

    [Fact]
    public void ListExercises_MergesNamesIgnoringCaseAndWhitespace()
    {
        var list = ExerciseHistory.ListExercises([New, Old]);

        var bench = Assert.Single(list, s => s.Name.Equals("жим лежа", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(3, bench.SetCount); // 2 + 1
        Assert.Equal(new DateTime(2026, 12, 10), bench.LastDate);
    }

    [Fact]
    public void ListExercises_DisplayName_TakesLatestWorkoutSpelling()
    {
        // "жим лежа" (старая) и "Жим лежа" (новая) — одно упражнение;
        // отображаем написание из самой свежей тренировки
        var list = ExerciseHistory.ListExercises([Old, New]);
        var bench = list.First(s => s.Name.Equals("жим лежа", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Жим лежа", bench.Name);
    }

    [Fact]
    public void ListExercises_CountsAllAndTracksLastDate()
    {
        var list = ExerciseHistory.ListExercises([Old, New]);

        Assert.Equal(3, list.Count); // жим лежа, присед, тяга
        var squat = Assert.Single(list, s => s.Name == "присед");
        Assert.Equal(1, squat.SetCount);
        Assert.Equal(new DateTime(2026, 11, 1), squat.LastDate);
    }

    [Fact]
    public void ListExercises_SkipsEmptyNames()
    {
        var workouts = new[] { Workout(new DateTime(2026, 12, 1), ("", [(60m, 8)]), ("  ", [(60m, 8)]), ("жим лежа", [(60m, 8)])) };

        var list = ExerciseHistory.ListExercises(workouts);
        var summary = Assert.Single(list);
        Assert.Equal("жим лежа", summary.Name);
        Assert.Equal(1, summary.SetCount);
    }

    [Fact]
    public void Timeline_ReturnsSetsOldestFirst_WithDates()
    {
        var timeline = ExerciseHistory.Timeline([New, Old], "жим лежа");

        Assert.Equal(
            [
                new SetEntry(new DateTime(2026, 11, 1), 60m, 8),
                new SetEntry(new DateTime(2026, 11, 1), 60m, 8),
                new SetEntry(new DateTime(2026, 12, 10), 70m, 5),
            ],
            timeline);
    }

    [Fact]
    public void Timeline_MatchesNameIgnoringCase()
    {
        // в хронологии «Жим лежа» (новая тренировка) тоже участвует
        Assert.Equal(3, ExerciseHistory.Timeline([Old, New], "ЖИМ ЛЕЖА").Count);
    }

    [Fact]
    public void Timeline_UnknownExercise_ReturnsEmpty()
    {
        Assert.Empty(ExerciseHistory.Timeline([Old, New], "болтание на кольцах"));
    }

    [Fact]
    public void Timeline_WorkoutsWithoutTheExercise_AreSkipped()
    {
        // присед встречался только в старой тренировке
        var timeline = ExerciseHistory.Timeline([Old, New], "присед");
        Assert.Equal(new SetEntry(new DateTime(2026, 11, 1), 80m, 5), Assert.Single(timeline));
    }

    [Fact]
    public void Timeline_EmptyInput_ReturnsEmpty()
    {
        Assert.Empty(ExerciseHistory.Timeline([], "жим лежа"));
    }

    [Fact]
    public void Timeline_SetsOrderWithinWorkoutPreserved()
    {
        var workout = Workout(new DateTime(2026, 12, 1), ("тяга", [(50m, 1), (60m, 2), (70m, 3)]));

        var timeline = ExerciseHistory.Timeline([workout], "тяга");

        Assert.Equal([50m, 60m, 70m], timeline.Select(t => t.Weight));
        Assert.Equal([1, 2, 3], timeline.Select(t => t.Reps));
    }

    // --- LastSetBefore: подсказка последнего подхода (тикет 07) ---

    [Fact]
    public void LastSetBefore_TakesLatestWorkoutAndItsLastSet()
    {
        // «жим лежа»: 2026-11-01 → 60×8; 2026-12-10 → 70×5 (последний по порядку)
        var last = ExerciseHistory.LastSetBefore([Old, New], "жим лежа", new DateTime(2026, 12, 14));

        Assert.Equal((70m, 5), (last!.Weight, last.Reps));
    }

    [Fact]
    public void LastSetBefore_IgnoresWorkoutOrder()
    {
        var expected = ExerciseHistory.LastSetBefore([Old, New], "жим лежа", new DateTime(2026, 12, 14));
        var reversed = ExerciseHistory.LastSetBefore([New, Old], "жим лежа", new DateTime(2026, 12, 14));

        Assert.Equal(expected, reversed);
    }

    [Fact]
    public void LastSetBefore_MatchesNameIgnoringCaseAndWhitespace()
    {
        // «Жим лежа» (новая) и запрос « жим ЛЕЖА » — одно упражнение (как в ListExercises)
        var last = ExerciseHistory.LastSetBefore([Old, New], "  ЖИМ ЛЕЖА  ", new DateTime(2026, 12, 14));

        Assert.Equal((70m, 5), (last!.Weight, last.Reps));
    }

    [Fact]
    public void LastSetBefore_TakesLastSetWithinWorkout()
    {
        // 60×8, 60×7, 60×6 → подсказка 60×6 (критерий тикета 07)
        var workout = Workout(new DateTime(2026, 11, 1), ("жим лежа", [(60m, 8), (60m, 7), (60m, 6)]));

        var last = ExerciseHistory.LastSetBefore([workout], "жим лежа", new DateTime(2026, 12, 14));

        Assert.Equal((60m, 6), (last!.Weight, last.Reps));
    }

    [Fact]
    public void LastSetBefore_SkipsSameDayWorkout()
    {
        // сегодняшняя тренировка не «прошлая»: 2026-12-14 → 100×1, 2026-12-01 → 50×3
        var today = Workout(new DateTime(2026, 12, 14), ("жим лежа", [(100m, 1)]));
        var earlier = Workout(new DateTime(2026, 12, 1), ("жим лежа", [(50m, 3)]));

        var last = ExerciseHistory.LastSetBefore([today, earlier], "жим лежа", new DateTime(2026, 12, 14));

        Assert.Equal((50m, 3), (last!.Weight, last.Reps));
    }

    [Fact]
    public void LastSetBefore_SkipsExercisesWithoutSets()
    {
        // в более свежей тренировке упражнение без подходов — подсказка уходит в более раннюю
        var empty = Workout(new DateTime(2026, 12, 10), ("жим лежа", []));

        var last = ExerciseHistory.LastSetBefore([empty, Old], "жим лежа", new DateTime(2026, 12, 14));

        Assert.Equal((60m, 8), (last!.Weight, last.Reps));
    }

    [Fact]
    public void LastSetBefore_UnknownExerciseOrEmptyHistory_ReturnsNull()
    {
        // новое упражнение (и пустая история) — подсказки нет: поля пустые, «+ Подход» пишет пустой подход
        Assert.Null(ExerciseHistory.LastSetBefore([Old, New], "болтание на кольцах", new DateTime(2026, 12, 14)));
        Assert.Null(ExerciseHistory.LastSetBefore([], "жим лежа", new DateTime(2026, 12, 14)));
    }

    [Fact]
    public void LastSetBefore_EmptyExerciseName_ReturnsNull()
    {
        Assert.Null(ExerciseHistory.LastSetBefore([Old], "   ", new DateTime(2026, 12, 14)));
    }

    [Fact]
    public void LastSetBefore_UsesDateOnly_IgnoresTimeOfDay()
    {
        // дата тренировки — только день: «вчora вечером» vs «сегодня утром»
        var lateYesterday = new Workout
        {
            Date = new DateTime(2026, 12, 13, 22, 30, 0),
            Exercises = { new Exercise { Name = "жим лежа", Sets = { new WorkoutSet { Weight = 80m, Reps = 3 } } } },
        };

        var last = ExerciseHistory.LastSetBefore([lateYesterday], "жим лежа", new DateTime(2026, 12, 14, 8, 0, 0));

        Assert.Equal((80m, 3), (last!.Weight, last.Reps));
    }
}