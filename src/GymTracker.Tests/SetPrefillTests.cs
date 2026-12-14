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
    public void WeightText_HugeIntegerWeight_FormatsWithoutOverflow()
    {
        // вес за пределами long (валидация принимает любой decimal ≥ 0): форматирование
        // не должно давать переполнение приведением к long — «99999999999999999999», а не «-9223372036854775808»
        Assert.Equal("99999999999999999999", SetPrefill.WeightText(99999999999999999999m, Ru));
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
    public void InputTexts_ExerciseWithSets_ReturnsLastSetFormatted()
    {
        // поля упражнения предзаполняются его ПОСЛЕДНИМ подходом (тикет 06):
        // 60×8, затем 60,5×5 → в полях «60,5» и «5»
        var exercise = new Exercise
        {
            Name = "жим лежа",
            Sets = { new WorkoutSet { Weight = 60m, Reps = 8 }, new WorkoutSet { Weight = 60.5m, Reps = 5 } },
        };

        var texts = SetPrefill.InputTexts(exercise, Ru);
        Assert.Equal("60,5", texts.Weight);
        Assert.Equal("5", texts.Reps);
    }

    [Fact]
    public void InputTexts_ExerciseWithoutSets_ReturnsEmptyTexts()
    {
        // у упражнения без подходов предзаполнять нечем — поля пустые (решение 3 тикета 06)
        var exercise = new Exercise { Name = "жим лежа" };

        var texts = SetPrefill.InputTexts(exercise, Ru);
        Assert.Equal(string.Empty, texts.Weight);
        Assert.Equal(string.Empty, texts.Reps);
    }

    [Fact]
    public void PlaceholderHints_SeparateFields_WeightInWeight_RepsInReps()
    {
        // подсказки (тикет 07) по полям раздельно — решение владельца 2026-12-14:
        // в поле веса одно число, в поле повторений другое (не «20 × 10» в обоих)
        var hints = SetPrefill.PlaceholderHints(new WorkoutSet { Weight = 60m, Reps = 8 }, Ru);
        Assert.Equal("60", hints!.Value.Weight);
        Assert.Equal("8", hints.Value.Reps);
    }

    [Fact]
    public void PlaceholderHints_FormatsWeight_SameRuleAsValue()
    {
        // вес подсказки форматируется тем же правилом, что и значение: дробный — «60,5»
        var hints = SetPrefill.PlaceholderHints(new WorkoutSet { Weight = 60.5m, Reps = 5 }, Ru);
        Assert.Equal("60,5", hints!.Value.Weight);
        Assert.Equal("5", hints.Value.Reps);
    }

    [Fact]
    public void PlaceholderHints_NoLastSet_ReturnsNull()
    {
        // прошлой тренировки с упражнением нет — подсказки нет (поля как раньше)
        Assert.Null(SetPrefill.PlaceholderHints(null));
    }
}