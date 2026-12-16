using System.Globalization;
using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// ExerciseChart без сети и Blazor: дни упражнения (Лучший подход дня + Объём),
/// Период (границы скользящего окна), «круглые» границы оси Y, координаты точек
/// и инвариантный формат чисел для SVG-атрибутов. Даты — от today (Период —
/// скользящее окно), остальные — фиксированные.
/// </summary>
public class ExerciseChartTests
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Подход «N дней назад» (0 — сегодня).</summary>
    private static SetEntry Ago(int days, decimal weight, int reps) =>
        new(DateTime.Today.AddDays(-days), weight, reps);

    // ---- Агрегация дней ----

    [Fact]
    public void Days_BestSetOfDay_MaxWeightTieBreakMaxReps()
    {
        var day = Assert.Single(ExerciseChart.Days(
            [new SetEntry(new DateTime(2026, 11, 1), 60m, 8),
             new SetEntry(new DateTime(2026, 11, 1), 70m, 3),
             new SetEntry(new DateTime(2026, 11, 1), 70m, 5)],
            null));

        Assert.Equal(new DateTime(2026, 11, 1), day.Date);
        Assert.Equal(70m, day.Weight); // max веса
        Assert.Equal(5, day.Reps); // tie-break 70/3 vs 70/5 — max повторений
        Assert.Equal(60m * 8 + 70m * 3 + 70m * 5, day.Volume); // Объём — все подходы дня
    }

    [Fact]
    public void Days_TwoWorkoutsSameDay_AggregateIntoOneDay()
    {
        var date = new DateTime(2026, 11, 1);
        var days = ExerciseChart.Days(
            [new SetEntry(date, 60m, 5), new SetEntry(date, 80m, 3), new SetEntry(date, 50m, 8)],
            null);

        var day = Assert.Single(days); // две «тренировки» в один день — один день
        Assert.Equal(80m, day.Weight);
        Assert.Equal(3, day.Reps);
        Assert.Equal(60m * 5 + 80m * 3 + 50m * 8, day.Volume);
    }

    [Fact]
    public void Days_WorkoutOrder_DoesNotMatter()
    {
        var a = new SetEntry(new DateTime(2026, 10, 1), 60m, 5);
        var b = new SetEntry(new DateTime(2026, 11, 1), 70m, 3);
        var c = new SetEntry(new DateTime(2026, 12, 1), 80m, 1);

        var forward = ExerciseChart.Days([a, b, c], null);
        var reversed = ExerciseChart.Days([c, b, a], null);

        Assert.Equal(forward, reversed);
        Assert.Equal([new DateTime(2026, 10, 1), new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)],
            forward.Select(d => d.Date));
    }

    [Fact]
    public void Days_ExerciseWithoutSets_NoDay()
    {
        // день без подходов не появляется: упражнение с пустым Sets не даёт записей
        // в хронологии (ExerciseHistory.Timeline), а Days строится по хронологии
        var workout = new Workout
        {
            Date = new DateTime(2026, 11, 1),
            Exercises = [new Exercise { Name = "жим", Sets = [] }],
        };

        var timeline = ExerciseHistory.Timeline([workout], "жим");

        Assert.Empty(timeline);
        Assert.Empty(ExerciseChart.Days(timeline, null));
    }

    // ---- Период ----

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(365)]
    public void Days_Period_SlidingWindow_InclusiveTodayAndCutoff(int period)
    {
        var entries = new[]
        {
            Ago(period + 1, 60m, 5), // за границей — отсекается
            Ago(period, 65m, 5), // граница «Today − N» входит
            Ago(1, 70m, 5),
            Ago(0, 75m, 5), // «сегодня» входит
        };

        var days = ExerciseChart.Days(entries, period);

        Assert.Equal([period, 1, 0], days.Select(d => (DateTime.Today - d.Date).Days));
    }

    [Fact]
    public void Days_PeriodAll_NoCutoff()
    {
        var days = ExerciseChart.Days([Ago(1000, 60m, 5), Ago(400, 65m, 5)], null);

        Assert.Equal(2, days.Count); // «Всё» — без отсечки
    }

    // ---- «Круглые» границы оси Y ----

    [Fact]
    public void NiceBounds_Weight_StepFirstWithAtMost4Intervals()
    {
        // правило: ступень — первая из [2.5, 5, 10, 20, 25], дающая ≤ 4 интервалов;
        // 20/5 = 4 → ступень 5; границы вниз/вверх по ступени — 60 и 80 уже круглые
        var (lo, hi, step) = ExerciseChart.NiceBounds(60, 80, ChartMetric.Weight);

        Assert.Equal(5, step);
        Assert.Equal(60, lo);
        Assert.Equal(80, hi);
    }

    [Fact]
    public void NiceBounds_RoundsOutward_WhenDataNotOnStepGrid()
    {
        // 62→78: 16/2.5 = 6.4 > 4, 16/5 = 3.2 ≤ 4 → ступень 5; 62→60, 78→80 — прогресс виден
        var (lo, hi, step) = ExerciseChart.NiceBounds(62, 78, ChartMetric.Weight);

        Assert.Equal(5, step);
        Assert.Equal(60, lo);
        Assert.Equal(80, hi);
    }

    [Fact]
    public void NiceBounds_FlatData_OneStepWindowEachSide()
    {
        var (lo, hi, step) = ExerciseChart.NiceBounds(60, 60, ChartMetric.Weight);

        Assert.Equal(2.5, step); // ступень — первая из списка
        Assert.Equal(57.5, lo); // ±1 ступень, по круглым границам
        Assert.Equal(62.5, hi);
    }

    [Fact]
    public void NiceBounds_SpanExactlyOneStep_DataOnGrid()
    {
        // max − min ровно равно ступени: 5/2.5 = 2 ≤ 4 → ступень 2.5, границы 60→65
        var (lo, hi, step) = ExerciseChart.NiceBounds(60, 65, ChartMetric.Weight);

        Assert.Equal(2.5, step);
        Assert.Equal(60, lo);
        Assert.Equal(65, hi);
    }

    [Fact]
    public void NiceBounds_RepsStepList()
    {
        // 3→12: 9/1 = 9 > 4, 9/2 = 4.5 > 4, 9/3 = 3 ≤ 4 → ступень 3
        var (lo, hi, step) = ExerciseChart.NiceBounds(3, 12, ChartMetric.Reps);

        Assert.Equal([1, 2, 3, 5], ExerciseChart.Steps(ChartMetric.Reps));
        Assert.Equal(3, step);
        Assert.Equal(3, lo);
        Assert.Equal(12, hi);
    }

    [Fact]
    public void NiceBounds_VolumeStepList_RoundsToTonScale()
    {
        // 100→1600: 1500/200 = 7.5 > 4, 1500/500 = 3 ≤ 4 → ступень 500; 100→0, 1600→2000
        var (lo, hi, step) = ExerciseChart.NiceBounds(100, 1600, ChartMetric.Volume);

        Assert.Equal([200, 500, 1000, 2000], ExerciseChart.Steps(ChartMetric.Volume));
        Assert.Equal(500, step);
        Assert.Equal(0, lo);
        Assert.Equal(2000, hi);
    }

    [Theory]
    // разброс больше всех ступеней списка: ступень — крупнейшая (интервалов будет > 4),
    // граница не бросает исключение (находка ревью 2026-12-16: steps.First без фолбэка)
    [InlineData(ChartMetric.Reps, 5, 30, 5, 5, 30)]
    [InlineData(ChartMetric.Volume, 1000, 11000, 2000, 0, 12000)]
    [InlineData(ChartMetric.Weight, 40, 200, 25, 25, 200)]
    [InlineData(ChartMetric.Weight, 0, 120, 25, 0, 125)]
    public void NiceBounds_SpanBeyondAllSteps_LargestStepFallback(
        ChartMetric metric, double min, double max, double expectedStep, double expectedLo, double expectedHi)
    {
        var (lo, hi, step) = ExerciseChart.NiceBounds(min, max, metric);

        Assert.Equal(expectedStep, step);
        Assert.Equal(expectedLo, lo);
        Assert.Equal(expectedHi, hi);
    }

    // ---- Координаты ----

    [Fact]
    public void X_ProportionalToRealDates()
    {
        var first = new DateTime(2026, 10, 1);
        var last = new DateTime(2026, 10, 11);

        Assert.Equal(0, ExerciseChart.X(first, first, last, 0, 100));
        Assert.Equal(50, ExerciseChart.X(first.AddDays(5), first, last, 0, 100));
        Assert.Equal(100, ExerciseChart.X(last, first, last, 0, 100));
        // «дырявая» шкала: середина по датам, а не по порядковому номеру точки
        Assert.Equal(20, ExerciseChart.X(first.AddDays(2), first, last, 0, 100));
    }

    [Fact]
    public void X_SingleDay_CenterOfPlot()
    {
        var day = new DateTime(2026, 10, 1);

        Assert.Equal(50, ExerciseChart.X(day, day, day, 0, 100));
    }

    [Fact]
    public void Y_MapsBoundsToPlotEdges()
    {
        Assert.Equal(10, ExerciseChart.Y(100, 50, 100, 10, 150)); // hi → верх
        Assert.Equal(150, ExerciseChart.Y(50, 50, 100, 10, 150)); // lo → низ
        Assert.Equal(80, ExerciseChart.Y(75, 50, 100, 10, 150)); // середина
    }

    // ---- Форматы ----

    [Fact]
    public void AttrNum_InvariantCultures_DotSeparator()
    {
        // SVG-атрибуты: инвариант вне зависимости от локали машины
        Assert.Equal("60.5", ExerciseChart.AttrNum(60.5));
        Assert.Equal("60", ExerciseChart.AttrNum(60));
    }

    [Fact]
    public void DayText_ShortRussianDate()
    {
        Assert.Equal("5 мар", ExerciseChart.DayText(new DateTime(2026, 3, 5)));
        Assert.Equal("1 дек", ExerciseChart.DayText(new DateTime(2026, 12, 1)));
    }

    [Fact]
    public void MetricValue_PerMetric_UsesGivenCulture()
    {
        var day = new ChartDay(new DateTime(2026, 11, 1), 62.5m, 5, 1500m);

        Assert.Equal("62,5 кг", ExerciseChart.MetricValue(day, ChartMetric.Weight, Ru));
        Assert.Equal("5 повт", ExerciseChart.MetricValue(day, ChartMetric.Reps, Ru));
        Assert.Equal("1,5 т", ExerciseChart.MetricValue(day, ChartMetric.Volume, Ru));
        Assert.Equal("1.5 т", ExerciseChart.MetricValue(day, ChartMetric.Volume, Inv));
        Assert.Equal("62.5 кг", ExerciseChart.MetricValue(day, ChartMetric.Weight, Inv));
    }

    [Fact]
    public void VolumeText_KiloBelow1000_TonsAbove()
    {
        Assert.Equal("600 кг", ExerciseChart.VolumeText(600m, Ru));
        Assert.Equal("999,9 кг", ExerciseChart.VolumeText(999.9m, Ru)); // ниже 1000 — кг
        Assert.Equal("1 т", ExerciseChart.VolumeText(1000m, Ru)); // граница — тонны
        Assert.Equal("1,2 т", ExerciseChart.VolumeText(1234m, Ru)); // округление «0.#»
    }

    [Fact]
    public void AxisValue_TonsForBigVolume()
    {
        Assert.Equal("2 т", ExerciseChart.AxisValue(2000, ChartMetric.Volume, Inv));
        Assert.Equal("1,5 т", ExerciseChart.AxisValue(1500, ChartMetric.Volume, Ru));
        Assert.Equal("60", ExerciseChart.AxisValue(60, ChartMetric.Weight, Inv));
    }
}