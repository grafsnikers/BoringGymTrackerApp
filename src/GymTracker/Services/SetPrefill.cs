using System.Globalization;
using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Чистая логика предзаполнения полей ввода на /record (тикет 06): поля
/// ввода упражнения сразу получают вес и повторения последнего добавленного
/// именно ЭТОГО упражнения подхода — следующий подход добавляется тапом
/// «+ Подход» без ввода, поля других упражнений не затрагиваются.
/// Формат веса зависит от культуры (параметр или CurrentCulture по умолчанию —
/// поведение не зависит от локали машины); повторения — целое, культура им не нужна.
/// </summary>
public static class SetPrefill
{
    /// <summary>Текст веса для поля ввода: целое — «60» (без «60,0»), дробное сохраняется — «60,5».</summary>
    public static string WeightText(decimal weight, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        return weight == decimal.Truncate(weight)
            ? weight.ToString("0", culture) // «0» — целое без десятичной части; без приведения к long (OverflowException на весах > long.MaxValue)
            : weight.ToString(culture);
    }

    /// <summary>
    /// Текст повторений для поля ввода: целое без разделителей разрядов («8», «12»).
    /// InvariantCulture осознанно: повторения — целое без десятичного разделителя,
    /// формат согласован с разбором ввода (TryParseReps в Record.razor).
    /// </summary>
    public static string RepsText(int reps) => reps.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Тексты полей ввода упражнения: его последний подход (если подходы есть)
    /// или пустые строки — у упражнения без подходов предзаполнять нечем
    /// (решение 3 тикета 06).
    /// </summary>
    public static (string Weight, string Reps) InputTexts(Exercise exercise, CultureInfo? culture = null)
    {
        var sets = exercise.Sets;
        return sets.Count > 0
            ? (WeightText(sets[^1].Weight, culture), RepsText(sets[^1].Reps))
            : (string.Empty, string.Empty);
    }

    /// <summary>
    /// Подсказки (placeholder) полей ввода упражнения по отдельности (тикет 07,
    /// решение владельца 2026-12-14): поле веса — «60», поле повторений — «8»
    /// (последний подход прошлой тренировки, его выбирает
    /// <see cref="ExerciseHistory.LastSetBefore"/>), если подходов у упражнения
    /// ещё нет; null — подсказывать нечем (прошлой тренировки нет), поля
    /// остаются как раньше. Общая строка «60 × 8» в оба поля отменена: в узком
    /// поле «20 × 10» читается как одно число.
    /// </summary>
    public static (string Weight, string Reps)? PlaceholderHints(WorkoutSet? lastSet, CultureInfo? culture = null)
    {
        if (lastSet is null)
        {
            return null;
        }

        return (WeightText(lastSet.Weight, culture), RepsText(lastSet.Reps));
    }
}
