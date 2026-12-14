using System.Globalization;

namespace GymTracker.Services;

/// <summary>
/// Кнопки «+» / «−» у веса и повторов на /record (тикет 08): изменение значения
/// поля на единицу. Чистая логика — без DOM и Blazor: /record только подставляет
/// текст поля, здесь — шаг, нижние границы и база для пустого поля.
/// Формат текста тот же, что у предзаполнения (<see cref="SetPrefill"/>):
/// вес «60» / «60,5», повторы — целое без разделителей.
/// </summary>
public static class SetStepper
{
    /// <summary>Шаг: +1 кг и +1 повтор (решение владельца: без «+2,5» и списков шагов).</summary>
    public const decimal WeightStep = 1m;
    public const int RepsStep = 1;

    /// <summary>Нижние границы: вес не уходит ниже 0, повторы — ниже 1.</summary>
    public const decimal WeightMin = 0m;
    public const int RepsMin = 1;

    /// <summary>
    /// Разбор веса: «60» и «60,5»; без <paramref name="culture"/> принимаются обе
    /// формы разделителя (запятая или точка) — сначала культура машины, затем
    /// invariant, как в мобильной раскладке. Отрицательный вес — не вес.
    /// </summary>
    public static bool TryParseWeight(string? text, out decimal weight, CultureInfo? culture = null)
    {
        weight = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (culture is not null)
        {
            return decimal.TryParse(trimmed, NumberStyles.Number, culture, out weight) && weight >= 0;
        }

        return (decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.CurrentCulture, out weight)
                || decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out weight))
               && weight >= 0;
    }

    /// <summary>Разбор повторов: целое (invariant — разделитель разрядов не нужен).</summary>
    public static bool TryParseReps(string? text, out int reps) =>
        int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out reps);

    /// <summary>
    /// Вес после шага <paramref name="delta"/> (±<see cref="WeightStep"/>): «60» → «61»,
    /// «60,5» → «61,5» — дробная часть сохраняется, округления нет.
    /// Пустое поле берёт базой <paramref name="baseWeight"/> (предзаполнение тикета 06
    /// или подсказка тикета 07), а не 0 — иначе «+» из пустого поля дал бы «1 кг».
    /// null — no-op: вышли за нижнюю границу, базы нет либо в поле не число.
    /// </summary>
    public static string? AdjustWeight(string? text, decimal? baseWeight, decimal delta, CultureInfo? culture = null)
    {
        if (!TryParseWeight(text, out var current, culture))
        {
            if (!string.IsNullOrWhiteSpace(text) || baseWeight is null)
            {
                return null; // мусор в поле или базы нет — угадывать не будем
            }

            current = baseWeight.Value;
        }

        var next = current + delta;
        return next < WeightMin ? null : SetPrefill.WeightText(next, culture);
    }

    /// <summary>
    /// Повторы после шага <paramref name="delta"/> (±<see cref="RepsStep"/>). Правила те же,
    /// что у веса; нижняя граница 1 — подход с 0 повторений бессмысленен и валидацией
    /// не проходит.
    /// </summary>
    public static string? AdjustReps(string? text, int? baseReps, int delta)
    {
        if (!TryParseReps(text, out var current))
        {
            if (!string.IsNullOrWhiteSpace(text) || baseReps is null)
            {
                return null;
            }

            current = baseReps.Value;
        }

        var next = current + delta;
        return next < RepsMin ? null : SetPrefill.RepsText(next);
    }
}