using System.Globalization;
using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// SetPrefill — предзаполнение полей веса/повторов на /record после добавления
/// подхода (тикет 06): поля сразу содержат числа добавленного подхода.
/// Культура передаётся аргументом — тесты не зависят от локали машины
/// и не мутируют глобальное состояние.
/// </summary>
public class SetPrefillTests
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    [Fact]
    public void WeightText_WholeWeight_WithoutDecimalPart()
    {
        // «60», а не «60,0» — вес без дробной части не получает десятичный разделитель
        Assert.Equal("60", SetPrefill.WeightText(60m, Ru));
    }

    [Fact]
    public void WeightText_FractionalWeight_KeepsDecimalPart()
    {
        // дробный вес сохраняется: «60,5» остаётся «60,5» (критерий тикета 06)
        Assert.Equal("60,5", SetPrefill.WeightText(60.5m, Ru));
    }

    [Fact]
    public void WeightText_UsesGivenCulture_NotMachineLocale()
    {
        // та же величина в invariant-культуре — «60.5»: формат определяет culture-аргумент
        Assert.Equal("60.5", SetPrefill.WeightText(60.5m, CultureInfo.InvariantCulture));
        Assert.Equal("60", SetPrefill.WeightText(60m, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void WeightText_Zero_ReturnsZero()
    {
        // нулевой вес (допустим при валидации ≥ 0) — «0»
        Assert.Equal("0", SetPrefill.WeightText(0m, Ru));
    }

    [Fact]
    public void RepsText_PlainInteger_NoFormatting()
    {
        // повторения — целое без разделителей разрядов: «8», а не «8,0»
        Assert.Equal("8", SetPrefill.RepsText(8));
        Assert.Equal("12", SetPrefill.RepsText(12));
    }

    [Fact]
    public void LastAddedSet_EmptyWorkout_ReturnsNull()
    {
        Assert.Null(SetPrefill.LastAddedSet(new Workout()));
    }

    [Fact]
    public void LastAddedSet_WorkoutWithoutSets_ReturnsNull()
    {
        // упражнения без подходов «не крадут» последний добавленный подход
        var workout = new Workout { Exercises = { new Exercise { Name = "жим лежа" } } };
        Assert.Null(SetPrefill.LastAddedSet(workout));
    }

    [Fact]
    public void LastAddedSet_ReturnsLastSetOfLastExerciseWithSets()
    {
        var workout = new Workout
        {
            Exercises =
            {
                new Exercise { Name = "жим лежа", Sets = { new WorkoutSet { Weight = 60m, Reps = 8 } } },
                new Exercise { Name = "присед" }, // без подходов — пропускается
                new Exercise
                {
                    Name = "тяга",
                    Sets = { new WorkoutSet { Weight = 80m, Reps = 5 }, new WorkoutSet { Weight = 80m, Reps = 3 } },
                },
            },
        };

        // последний добавленный подход — последний подход последнего упражнения с подходами
        var last = SetPrefill.LastAddedSet(workout);
        Assert.NotNull(last);
        Assert.Equal(80m, last!.Weight);
        Assert.Equal(3, last.Reps);
    }
}