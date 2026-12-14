using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Русское склонение (тикет 20, дубль S1): прежние локальные копии Pluralize
/// на /history и /exercises переехали сюда — поведение идентично.
/// </summary>
public class RussianPluralizationTests
{
    [Theory]
    [InlineData(0, "подходов")]
    [InlineData(1, "подход")]
    [InlineData(2, "подхода")]
    [InlineData(4, "подхода")]
    [InlineData(5, "подходов")]
    [InlineData(10, "подходов")]
    [InlineData(11, "подходов")]
    [InlineData(12, "подходов")]
    [InlineData(14, "подходов")]
    [InlineData(21, "подход")]
    [InlineData(22, "подхода")]
    [InlineData(24, "подхода")]
    [InlineData(25, "подходов")]
    [InlineData(100, "подходов")]
    [InlineData(101, "подход")]
    [InlineData(111, "подходов")]
    [InlineData(115, "подходов")]
    [InlineData(121, "подход")]
    [InlineData(122, "подхода")]
    public void Pluralize_Подход(int count, string expected) =>
        Assert.Equal($"{count} {expected}", RussianPluralization.Pluralize(count, "подход", "подхода", "подходов"));

    [Theory]
    [InlineData(1, "упражнение")]
    [InlineData(2, "упражнения")]
    [InlineData(5, "упражнений")]
    [InlineData(11, "упражнений")]
    [InlineData(21, "упражнение")]
    public void Pluralize_Упражнение(int count, string expected) =>
        Assert.Equal($"{count} {expected}", RussianPluralization.Pluralize(count, "упражнение", "упражнения", "упражнений"));

    [Fact]
    public void Pluralize_Negative_UsesAbsoluteValue()
    {
        // прежняя копия брала Math.Abs — форма по модулю, число выводится как есть
        Assert.Equal("-1 подход", RussianPluralization.Pluralize(-1, "подход", "подхода", "подходов"));
        Assert.Equal("-5 подходов", RussianPluralization.Pluralize(-5, "подход", "подхода", "подходов"));
    }
}