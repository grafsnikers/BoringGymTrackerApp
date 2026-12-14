using System.Globalization;

namespace GymTracker.Services;

/// <summary>
/// Чистая логика предзаполнения полей ввода на /record после добавления
/// подхода (тикет 06): поля сразу получают вес и повторения добавленного
/// подхода — следующий подход добавляется тапом «+ Подход» без ввода.
/// Культура передаётся явно: поведение не зависит от локали машины.
/// </summary>
public static class SetPrefill
{
    /// <summary>Текст веса для поля ввода: целое — «60» (без «60,0»), дробное сохраняется — «60,5».</summary>
    public static string WeightText(decimal weight, CultureInfo culture) =>
        weight == decimal.Truncate(weight)
            ? ((long)weight).ToString(culture)
            : weight.ToString(culture);

    /// <summary>Текст повторений для поля ввода: целое без разделителей («8», «12»).</summary>
    public static string RepsText(int reps) => reps.ToString(CultureInfo.InvariantCulture);
}