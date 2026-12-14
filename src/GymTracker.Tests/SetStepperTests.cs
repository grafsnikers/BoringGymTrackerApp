using System.Globalization;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// SetStepper — кнопки «+»/«−» у веса и повторов на /record (тикет 08): шаг ±1,
/// сохранение дробной части веса, нижние границы 0 и 1, пустое поле берёт базой
/// предзаполненное значение (тикет 06/07). Культура передаётся аргументом —
/// тесты не зависят от локали машины.
/// </summary>
public class SetStepperTests
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    // ---- вес: шаг ±1 ----

    [Fact]
    public void AdjustWeight_Plus_RoundsUpByOne()
    {
        Assert.Equal("61", SetStepper.AdjustWeight("60", null, SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_Minus_RoundsDownByOne()
    {
        Assert.Equal("60", SetStepper.AdjustWeight("61", null, -SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_Fractional_KeepsFractionPart()
    {
        // «60,5» → «61,5», а не округление до «61» (решение тикета 08)
        Assert.Equal("61,5", SetStepper.AdjustWeight("60,5", null, SetStepper.WeightStep, Ru));
        Assert.Equal("59,5", SetStepper.AdjustWeight("60,5", null, -SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_InvariantCulture_DotSeparator()
    {
        Assert.Equal("61.5", SetStepper.AdjustWeight("60.5", null, SetStepper.WeightStep, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void AdjustWeight_WithoutCulture_AcceptsBothSeparators()
    {
        // мобильная раскладка: «60,5» и «60.5» разбираются в любой культуре машины
        Assert.NotNull(SetStepper.AdjustWeight("60,5", null, SetStepper.WeightStep));
        Assert.NotNull(SetStepper.AdjustWeight("60.5", null, SetStepper.WeightStep));
    }

    // ---- вес: нижняя граница ----

    [Fact]
    public void AdjustWeight_AtZero_MinusIsNoOp()
    {
        Assert.Null(SetStepper.AdjustWeight("0", null, -SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_OneMinus_One_ReachesZero()
    {
        Assert.Equal("0", SetStepper.AdjustWeight("1", null, -SetStepper.WeightStep, Ru));
    }

    // ---- вес: пустое поле и база ----

    [Fact]
    public void AdjustWeight_EmptyField_UsesBase_NotZero()
    {
        // «+» из пустого поля при базе 60 даёт «61», а не «1» (решение тикета 08)
        Assert.Equal("61", SetStepper.AdjustWeight(string.Empty, 60m, SetStepper.WeightStep, Ru));
        Assert.Equal("59", SetStepper.AdjustWeight("   ", 60m, -SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_EmptyField_FractionalBase_KeepsFractionPart()
    {
        Assert.Equal("61,5", SetStepper.AdjustWeight(string.Empty, 60.5m, SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_EmptyFieldWithoutBase_NoOp()
    {
        Assert.Null(SetStepper.AdjustWeight(string.Empty, null, SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_EmptyFieldBelowMin_NoOp()
    {
        // база 0 и «−»: ниже границы не уходим
        Assert.Null(SetStepper.AdjustWeight(string.Empty, 0m, -SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_GarbageText_NoOp()
    {
        // в поле не число — угадывать базу не будем
        Assert.Null(SetStepper.AdjustWeight("abc", 60m, SetStepper.WeightStep, Ru));
    }

    [Fact]
    public void AdjustWeight_NegativeInput_NotParsed()
    {
        // «-5» — не вес: база не подставляется, value из поля не разбирается
        Assert.Null(SetStepper.AdjustWeight("-5", null, SetStepper.WeightStep, Ru));
    }

    // ---- повторы ----

    [Fact]
    public void AdjustReps_PlusAndMinus_ByOne()
    {
        Assert.Equal("9", SetStepper.AdjustReps("8", null, SetStepper.RepsStep));
        Assert.Equal("7", SetStepper.AdjustReps("8", null, -SetStepper.RepsStep));
    }

    [Fact]
    public void AdjustReps_AtOne_MinusIsNoOp()
    {
        // подход с 0 повторений бессмысленен (валидация AddSet его не пропустит)
        Assert.Null(SetStepper.AdjustReps("1", null, -SetStepper.RepsStep));
        Assert.Equal("1", SetStepper.AdjustReps("2", null, -SetStepper.RepsStep));
    }

    [Fact]
    public void AdjustReps_EmptyField_UsesBase_NotZero()
    {
        Assert.Equal("9", SetStepper.AdjustReps(string.Empty, 8, SetStepper.RepsStep));
        Assert.Equal("7", SetStepper.AdjustReps(string.Empty, 8, -SetStepper.RepsStep));
    }

    [Fact]
    public void AdjustReps_EmptyFieldWithoutBase_NoOp()
    {
        Assert.Null(SetStepper.AdjustReps(string.Empty, null, SetStepper.RepsStep));
    }

    [Fact]
    public void AdjustReps_DecimalText_NotParsed()
    {
        // повторы — целое: «8,5» не число повторений
        Assert.Null(SetStepper.AdjustReps("8,5", 8, SetStepper.RepsStep));
    }

    [Fact]
    public void AdjustReps_NoGroupSeparators()
    {
        Assert.Equal("13", SetStepper.AdjustReps("12", null, SetStepper.RepsStep));
    }

    // ---- разбор ввода (его же держится «+ Подход») ----

    [Fact]
    public void TryParseWeight_AcceptsCommaAndDot()
    {
        Assert.True(SetStepper.TryParseWeight("60,5", out var comma, Ru));
        Assert.Equal(60.5m, comma);
        Assert.True(SetStepper.TryParseWeight("60.5", out var dot, CultureInfo.InvariantCulture));
        Assert.Equal(60.5m, dot);
    }

    [Fact]
    public void TryParseWeight_RejectsNegativeAndEmpty()
    {
        Assert.False(SetStepper.TryParseWeight("-1", out _, Ru));
        Assert.False(SetStepper.TryParseWeight("  ", out _, Ru));
        Assert.False(SetStepper.TryParseWeight(null, out _, Ru));
    }

    [Fact]
    public void TryParseReps_WholeOnly()
    {
        Assert.True(SetStepper.TryParseReps(" 8 ", out var reps));
        Assert.Equal(8, reps);
        Assert.False(SetStepper.TryParseReps("8,5", out _));
    }
}