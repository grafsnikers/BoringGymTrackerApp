using System.Globalization;

namespace GymTracker.Services;

/// <summary>
/// Метрика графика упражнения: одна линия — одно значение на день.
/// «Вес» — Лучший подход дня, «Повторы» — повторения того же подхода,
/// «Объём» — сумма вес × повторения всех подходов дня (GLOSSARY).
/// </summary>
public enum ChartMetric
{
    Weight,
    Reps,
    Volume,
}

/// <summary>Точка графика = день упражнения: дата + три Метрики дня.</summary>
/// <param name="Weight">Лучший подход дня: max веса, tie-break — max повторений.</param>
/// <param name="Reps">Повторения этого же лучшего подхода.</param>
/// <param name="Volume">Объём дня: сумма вес × повторения всех подходов (кг).</param>
public readonly record struct ChartDay(DateTime Date, decimal Weight, int Reps, decimal Volume);

/// <summary>
/// Математика карточки графика упражнения (/exercises, спека «График результатов
/// упражнения»): агрегация дней, Период, «круглые» границы оси Y, координаты точек.
/// Чистая логика (паттерн <see cref="ExerciseHistory"/>) — тестируется без Blazor и
/// без сети. Вход — хронология <see cref="SetEntry"/>: склейка имён сделана
/// <see cref="ExerciseHistory.Timeline"/>, здесь имена не сравниваются.
/// </summary>
public static class ExerciseChart
{
    private static readonly string[] Months =
        ["янв", "фев", "мар", "апр", "май", "июн", "июл", "авг", "сен", "окт", "ноя", "дек"];

    /// <summary>Ступени «круглости» оси Y под Метрику (кг / повторы / кг·повторы).</summary>
    private static readonly IReadOnlyDictionary<ChartMetric, double[]> StepLists = new Dictionary<ChartMetric, double[]>
    {
        [ChartMetric.Weight] = [2.5, 5, 10, 20, 25],
        [ChartMetric.Reps] = [1, 2, 3, 5],
        [ChartMetric.Volume] = [200, 500, 1000, 2000],
    };

    /// <summary>Периоды: скользящее окно от сегодня; «Всё» — без отсечки (дефолт).</summary>
    public static readonly IReadOnlyList<(string Label, int? Days)> Periods =
        [("3 мес", 90), ("Полгода", 180), ("Год", 365), ("Всё", null)];

    /// <summary>
    /// Дни упражнения из хронологии подходов: группировка по календарной дате
    /// (<see cref="Date.Date"/>), порядок тренировок не важен; две тренировки в один
    /// день — один день. Период — скользящее окно от <see cref="DateTime.Today"/>:
    /// «сегодня» и граница «Today − N» входят, «Today − N − 1» — уже нет;
    /// null — без отсечки («Всё»). Дни без подходов не появляются (в хронологию
    /// они не попадают). Результат отсортирован по дате.
    /// </summary>
    public static IReadOnlyList<ChartDay> Days(IReadOnlyList<SetEntry> entries, int? periodDays)
    {
        var cutoff = periodDays is int days ? DateTime.Today.AddDays(-days) : (DateTime?)null;

        return entries
            .Where(e => cutoff is null || e.Date.Date >= cutoff)
            .GroupBy(e => e.Date.Date)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                // Лучший подход дня: max веса, tie-break — max повторений
                var best = g.OrderByDescending(e => e.Weight).ThenByDescending(e => e.Reps).First();
                return new ChartDay(g.Key, best.Weight, best.Reps, g.Sum(e => e.Weight * e.Reps));
            })
            .ToList();
    }

    /// <summary>Число Метрики дня для линии и оси Y (единое значение для границ и координат).</summary>
    public static double MetricNumber(ChartDay day, ChartMetric metric) => metric switch
    {
        ChartMetric.Weight => (double)day.Weight,
        ChartMetric.Reps => day.Reps,
        _ => (double)day.Volume,
    };

    /// <summary>
    /// «Круглые» границы оси Y вблизи данных (не от нуля): ступень — первая из списка
    /// Метрики, дающая ≤ 4 интервалов; границы округлены наружу (вниз/вверх по ступени).
    /// Плоские данные (мин = макс) — окно ±1 ступень, тоже по круглым границам.
    /// Разброс больше всех ступеней списка (подтягивания 5→30, объём 1000→11000) —
    /// берётся самая крупная ступень списка (интервалов будет больше 4).
    /// </summary>
    public static (double lo, double hi, double step) NiceBounds(double min, double max, ChartMetric metric)
    {
        var steps = StepLists[metric];
        if (max - min < 1e-9)
        {
            var s = steps[0];
            return (Math.Floor((min - s) / s) * s, Math.Ceiling((max + s) / s) * s, s);
        }

        // FirstOrDefault на double даёт 0, если ни одна ступень не подошла — проверяем именно это,
        // а не «не null»: раньше здесь был First() без фолбэка, и разброс за пределами списка
        // ронял /exercises в blazor-error-ui (находка ревью 2026-12-16).
        var step = steps.FirstOrDefault(x => (max - min) / x <= 4);
        if (step <= 0)
        {
            step = steps[^1];
        }

        return (Math.Floor(min / step) * step, Math.Ceiling(max / step) * step, step);
    }

    /// <summary>Ступени «круглости» для Метрики (публичны для тестов всех трёх списков).</summary>
    public static IReadOnlyList<double> Steps(ChartMetric metric) => StepLists[metric];

    /// <summary>
    /// x точки по реальным датам: пропорционален числу дней от первой до последней
    /// (провалы без тренировок видны как пустые участки). Все точки в один день —
    /// x в центре области ([left, right] — границы области по x).
    /// </summary>
    public static double X(DateTime date, DateTime first, DateTime last, double left, double right)
    {
        var span = (last - first).TotalDays;
        return span < 0.5
            ? (left + right) / 2
            : left + (date - first).TotalDays / span * (right - left);
    }

    /// <summary>
    /// y значения по границам оси: lo → bottom, hi → top. hi &gt; lo всегда
    /// (<see cref="NiceBounds"/>).
    /// </summary>
    public static double Y(double value, double lo, double hi, double top, double bottom) =>
        top + (1 - (value - lo) / (hi - lo)) * (bottom - top);

    /// <summary>
    /// Число для SVG-атрибута и CSS: инвариантная культура («60.5») — запятая-разделитель
    /// от ru-локали ломает атрибуты SVG. Текст для человека — <see cref="FmtNum"/> (культура).
    /// </summary>
    public static string AttrNum(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Число для текста: культура по параметру или CurrentCulture (как в SetPrefill).</summary>
    public static string FmtNum(double v, CultureInfo? culture = null) =>
        v.ToString("0.#", culture ?? CultureInfo.CurrentCulture);

    /// <summary>Подпись значения на оси Y (без единиц; крупные объёмы — в тоннах, чтобы влезало).</summary>
    public static string AxisValue(double v, ChartMetric metric, CultureInfo? culture = null) =>
        metric == ChartMetric.Volume ? Tons(v, culture) ?? FmtNum(v, culture) : FmtNum(v, culture);

    /// <summary>«N т» при значении ≥ 1000 кг, иначе null — общий перевод в тонны для текста и оси Y.</summary>
    private static string? Tons(double v, CultureInfo? culture) =>
        v >= 1000 ? $"{FmtNum(v / 1000, culture)} т" : null;

    /// <summary>Короткая дата для осей X: «5 мар» (культура не влияет — подписи на русском).</summary>
    public static string DayText(DateTime date) => $"{date.Day} {Months[date.Month - 1]}";

    /// <summary>Значение Метрики дня крупным текстом героя: «80 кг» / «5 повт» / «1,5 т».</summary>
    public static string MetricValue(ChartDay day, ChartMetric metric, CultureInfo? culture = null) => metric switch
    {
        ChartMetric.Weight => $"{SetPrefill.WeightText(day.Weight, culture)} кг",
        ChartMetric.Reps => $"{SetPrefill.RepsText(day.Reps)} повт",
        _ => VolumeText(day.Volume, culture),
    };

    /// <summary>Объём в кг; при показе ≥ 1000 — тонны с округлением «0.#» (решение спеки).</summary>
    public static string VolumeText(decimal volume, CultureInfo? culture = null) =>
        Tons((double)volume, culture) ?? $"{SetPrefill.WeightText(volume, culture)} кг";
}