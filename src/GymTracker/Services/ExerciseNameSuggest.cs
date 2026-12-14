namespace GymTracker.Services;

/// <summary>
/// Подсказки названий упражнений при вводе на /record (тикет 09): чистая логика
/// поверх уже загруженных тренировок — запросов к GitHub нет. Кандидаты —
/// <see cref="ExerciseHistory.ListExercises"/>: уникальные имена без учёта
/// регистра и крайних пробелов, отображаемое имя — написание из самой свежей
/// тренировки с этим именем.
///
/// Метрика — триграммы (решение тикета: Левенштейн отклонён, он нормирует на
/// длину эталона и меряет правку всего слова). Голый Dice тоже не проходит
/// порог этого же тикета: для запроса «жим» (1 триграмма) и кандидата
/// «жим лежа» (6 триграмм) он равен 2·1/(1+6) ≈ 0,29 — ниже 0,34, хотя
/// человек видит продолжение знакомой фразы. Поэтому скор — максимум двух
/// величин:
/// <list type="bullet">
/// <item><description>Dice — симметричная близость наборов триграмм, ловит опечатки
/// («жим леха» ≈ «жим лежа»);</description></item>
/// <item><description>покрытие запроса |A∩B| / |A| — доля триграмм запроса,
/// найденных в кандидате: защищает случай «короткий запрос → длинное имя»
/// («жим» → «жим лежа» = 1,0, «присед» → «приседания со штангой» = 1,0).</description></item>
/// </list>
/// </summary>
public static class ExerciseNameSuggest
{
    /// <summary>Подсказок не больше пяти (решение тикета).</summary>
    public const int MaxSuggestions = 5;

    /// <summary>Меньше двух символов — подсказок нет: «ж» ещё ничего не значит.</summary>
    public const int MinQueryLength = 2;

    /// <summary>Порог показа: скор ниже — кандидата в подсказках нет.</summary>
    public const double ScoreThreshold = 0.34;

    /// <summary>
    /// Скор подстрочного fallback'а для короткого запроса (длина &lt; 3 — триграмм
    /// нет): выше порога, но ниже «точного» — «жи» показывать можно, ранжировать
    /// по покрытию нечем.
    /// </summary>
    private const double ShortQueryScore = 0.5;

    /// <summary>
    /// Нормализация для сравнения: нижний регистр, трим, повторы пробелов
    /// схлопнуты в один (те же правила, что у <see cref="ExerciseHistory"/>:
    /// «ЖИМ  ЛЕЖА» и «жим лежа» — одно имя). Регистр — инвариантный: интерфейс
    /// русский, латиница в именах упражнений не меняет смысл, а ToLowerInvariant
    /// не зависит от локали машины (тесты детерминированы).
    /// </summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words).ToLowerInvariant();
    }

    /// <summary>
    /// Близость запроса к названию упражнения: 0 — не похожи, 1 — полное совпадение
    /// или запрос целиком покрыт кандидатом. Пустой запрос или имя — 0.
    /// Запрос короче трёх символов — подстрочное вхождение (fallback тикета).
    /// </summary>
    public static double Score(string? query, string? candidate)
    {
        var q = Normalize(query);
        var c = Normalize(candidate);
        if (q.Length == 0 || c.Length == 0)
        {
            return 0;
        }

        if (q.Length < 3)
        {
            return c.Contains(q, StringComparison.Ordinal) ? ShortQueryScore : 0;
        }

        var queryTrigrams = Trigrams(q);
        var candidateTrigrams = Trigrams(c);
        var shared = queryTrigrams.Count(candidateTrigrams.Contains);
        if (shared == 0)
        {
            return 0;
        }

        var dice = 2.0 * shared / (queryTrigrams.Count + candidateTrigrams.Count);
        var coverage = (double)shared / queryTrigrams.Count;
        return Math.Max(dice, coverage);
    }

    /// <summary>
    /// Подсказки для введённого текста: до <see cref="MaxSuggestions"/> кандидатов
    /// с скором не ниже <see cref="ScoreThreshold"/>, по убыванию скора, при равенстве —
    /// по частоте использования (число подходов), затем по имени.
    /// Точное совпадение введённого имени с существующим упражнением (без учёта
    /// регистра и пробелов) — одна подсказка, каноническим написанием, без «похожих».
    /// Пустой/короткий ввод, пустой список — пустой результат (тикет 09: при
    /// неудачной загрузке тренировок подсказок просто нет).
    /// </summary>
    public static IReadOnlyList<ExerciseSummary> Suggest(IReadOnlyList<ExerciseSummary> exercises, string? query)
    {
        var q = Normalize(query);
        if (q.Length < MinQueryLength || exercises.Count == 0)
        {
            return [];
        }

        // Точное совпадение (ExerciseSummary — struct, поэтому поиск циклом:
        // FirstOrDefault не отличил бы «нашли» от default)
        foreach (var exercise in exercises)
        {
            if (Normalize(exercise.Name) == q)
            {
                return [exercise];
            }
        }

        return exercises
            .Select(e => (Summary: e, Score: Score(q, e.Name)))
            .Where(x => x.Score >= ScoreThreshold)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Summary.SetCount) // при равном скоре — чаще используемое
            .ThenBy(x => x.Summary.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxSuggestions)
            .Select(x => x.Summary)
            .ToList();
    }

    /// <summary>
    /// Триграммы строки (набор, без повторов). Строки короче трёх символов
    /// триграмм не имеют — у таких кандидатов работает только подстрочный
    /// fallback запроса; точное совпадение с ними ловит ветка дедупликации.
    /// </summary>
    private static HashSet<string> Trigrams(string value)
    {
        var trigrams = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i + 3 <= value.Length; i++)
        {
            trigrams.Add(value.Substring(i, 3));
        }

        return trigrams;
    }
}