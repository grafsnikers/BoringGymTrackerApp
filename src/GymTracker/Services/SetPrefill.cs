using System.Globalization;
using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Чистая логика предзаполнения полей ввода на /record после добавления
/// подхода (тикет 06): поля сразу получают вес и повторения последнего
/// добавленного подхода — следующий подход добавляется тапом «+ Подход»
/// без ввода. Формат веса зависит от культуры (параметр или CurrentCulture
/// по умолчанию — поведение не зависит от того, как написан вызывающий код);
/// повторения — целое, культура им не нужна.
/// </summary>
public static class SetPrefill
{
    /// <summary>Текст веса для поля ввода: целое — «60» (без «60,0»), дробное сохраняется — «60,5».</summary>
    public static string WeightText(decimal weight, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        return weight == decimal.Truncate(weight)
            ? ((long)weight).ToString(culture)
            : weight.ToString(culture);
    }

    /// <summary>
    /// Текст повторений для поля ввода: целое без разделителей разрядов («8», «12»).
    /// InvariantCulture осознанно: повторения — целое без десятичного разделителя,
    /// формат согласован с разбором ввода (TryParseReps в Record.razor).
    /// </summary>
    public static string RepsText(int reps) => reps.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Последний добавленный подход тренировки: последний подход последнего
    /// упражнения, где подходы есть (упражнения без подходов пропускаются).
    /// Null — если подходов нет ни у одного упражнения.
    /// </summary>
    public static WorkoutSet? LastAddedSet(Workout workout) =>
        workout.Exercises.LastOrDefault(e => e.Sets.Count > 0)?.Sets[^1];
}