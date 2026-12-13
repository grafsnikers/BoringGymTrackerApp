using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>Имя файла тренировки &lt;date&gt;-&lt;slug&gt;.json: детерминированный slug.</summary>
public class WorkoutFileNameTests
{
    private static readonly DateTime Date = new(2026, 12, 13);

    [Theory]
    [InlineData("Bench Press", "bench-press")]
    [InlineData("bench press", "bench-press")]
    [InlineData("  Bench   Press  ", "bench-press")]
    [InlineData("Bench-Press", "bench-press")]
    [InlineData("Squat (60kg)", "squat-60kg")]
    [InlineData("Deadlift!!", "deadlift")]
    [InlineData("Exercise 2", "exercise-2")]
    [InlineData("over_under", "over-under")]
    public void Slug_ТолькоЛатиницаЦИфрыДефисы(string exerciseName, string expected)
    {
        Assert.Equal(expected, WorkoutFileName.BuildSlug(exerciseName));
    }

    [Theory]
    [InlineData("Жим лёжа")]
    [InlineData("Приседания")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Slug_ПустойИлиНеЛатиница_FallbackWorkout(string? exerciseName)
    {
        // транслит не делается: кириллица отбрасывается, slug пустой → "workout"
        Assert.Equal("workout", WorkoutFileName.BuildSlug(exerciseName));
    }

    [Fact]
    public void Build_ИмяФайлаИзДатыИИмениПервойЗаписи()
    {
        Assert.Equal(
            "2026-12-13-bench-press.json",
            WorkoutFileName.Build(Date, "Bench Press"));
    }

    [Fact]
    public void Build_КириллическоеИмя_FallbackWorkout()
    {
        Assert.Equal("2026-12-13-workout.json", WorkoutFileName.Build(Date, "Жим лёжа"));
    }

    [Fact]
    public void BuildPath_КаталогData()
    {
        Assert.Equal(
            "data/2026-12-13-bench-press.json",
            WorkoutFileName.BuildPath(Date, "Bench Press"));
    }
}