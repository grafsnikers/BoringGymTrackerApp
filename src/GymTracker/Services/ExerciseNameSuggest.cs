namespace GymTracker.Services;

/// <summary>
/// Подсказки названий упражнений при вводе на /record: чистая логика поверх
/// уже загруженных тренировок и захардкоженного каталога — запросов к GitHub нет.
///
/// Кандидаты — два источника, один ранжированный список (тикет 14):
/// <list type="bullet">
/// <item><description>история (<see cref="ExerciseHistory.ListExercises"/>:
/// уникальные имена + число подходов); имя истории, узнаваемое в любом текстовом
/// поле записи каталога, сливается в эту запись (отображаемое имя — канон
/// каталога, число подходов — сумма); без совпадений имя истории становится
/// «сиротой» — отдельным кандидатом;</description></item>
/// <item><description>каталог (<see cref="ExerciseCatalog"/>): запись каталога —
/// кандидат, даже если истории нет вовсе.</description></item>
/// </list>
///
/// Метрика — тикет 09 (заморожена, тикет 14): триграммы (решение тикета:
/// Левенштейн отклонён, он нормирует на длину эталона и меряет правку всего
/// слова). Голый Dice тоже не проходит порог этого же тикета: для запроса «жим»
/// (1 триграмма) и кандидата «жим лежа» (6 триграмм) он равен 2·1/(1+6) ≈ 0,29 —
/// ниже 0,34, хотя человек видит продолжение знакомой фразы. Поэтому скор —
/// максимум двух величин:
/// <list type="bullet">
/// <item><description>Dice — симметричная близость наборов триграмм, ловит опечатки
/// («жим леха» ≈ «жим лежа»);</description></item>
/// <item><description>покрытие запроса |A∩B| / |A| — доля триграмм запроса,
/// найденных в кандидате: защищает случай «короткий запрос → длинное имя»
/// («жим» → «жим лежа» = 1,0, «присед» → «приседания со штангой» = 1,0).</description></item>
/// </list>
/// Скор кандидата — max по всем его текстовым полям (name, english_name,
/// синонимы), без весов полей (решение тикета 14). <c>muscle_group</c> —
/// мышечный ярус: слабое поле, строго ниже текстовых кандидатов.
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
    /// Подсказки для введённого текста — единый ранжированный список из истории
    /// и каталога (формула тикета 14): публичная проекция <see cref="ExerciseCandidate"/>
    /// (то, что показывает страница). Каталог берётся из <see cref="ExerciseCatalog.All"/>
    /// — параметра нет: источник един, подменять его вызывающим некому
    /// (тикет 21, Speculative Generality).
    /// </summary>
    public static IReadOnlyList<ExerciseSuggestion> Suggest(
        IReadOnlyList<ExerciseSummary> history,
        string? query) =>
        Rank(history, query)
            .Select(candidate => candidate.ToSuggestion())
            .ToList();

    /// <summary>
    /// Тот же конвейер, но с интерналом ранжирования (скор, Dice, ярус, индекс
    /// каталога) — для тестов формулы тикета 14; страница его не видит.
    /// <list type="number">
    /// <item><description>кандидаты: слияние имён истории с записями каталога
    /// (канон <see cref="ExerciseCatalogEntry.Name"/>, <see cref="ExerciseSummary.SetCount"/> —
    /// сумма), сироты истории — отдельные кандидаты;</description></item>
    /// <item><description>EXACT: запрос равен любому текстовому полю (Name /
    /// EnglishName / синонимы) любого кандидата — одна подсказка каноническим
    /// написанием, без «похожих»; при нескольких совпадениях — SetCount DESC
    /// (выше тот, что с историей), затем индекс каталога, затем имя;</description></item>
    /// <item><description>иначе скоринг и сортировка: текстовые кандидаты
    /// (score ≥ <see cref="ScoreThreshold"/>) выше мышечных, внутри — Score DESC →
    /// SetCount DESC → Dice поля-победителя DESC → индекс каталога ASC (сироты —
    /// в конце) → имя OrdinalIgnoreCase; не больше <see cref="MaxSuggestions"/>.</description></item>
    /// </list>
    /// Короткий ввод (&lt; <see cref="MinQueryLength"/>) — пустой результат;
    /// неудачная загрузка истории (пустой список) не мешает: каталог работает сам.
    /// </summary>
    internal static IReadOnlyList<ExerciseCandidate> Rank(
        IReadOnlyList<ExerciseSummary> history,
        string? query)
    {
        var q = Normalize(query);
        if (q.Length < MinQueryLength)
        {
            return [];
        }

        var candidates = BuildCandidates(history, ExerciseCatalog.All, q);

        var exact = candidates
            .Where(c => c.TextFields.Any(field => Normalize(field) == q))
            .OrderByDescending(c => c.SetCount) // выше тот, что с историей (раунд 2)
            .ThenBy(c => c.CatalogIndex)
            .ThenBy(c => c.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (exact.Count > 0)
        {
            return [exact[0]];
        }

        return candidates
            .Where(c => c.IsMuscleTier || c.Score >= ScoreThreshold)
            .OrderBy(c => c.IsMuscleTier ? 1 : 0) // все текстовые выше всех мышечных
            .ThenByDescending(c => c.IsMuscleTier ? 0 : c.Score)
            .ThenByDescending(c => c.SetCount)
            .ThenByDescending(c => c.IsMuscleTier ? 0 : c.WinningDice)
            .ThenBy(c => c.CatalogIndex)
            .ThenBy(c => c.Display, StringComparer.OrdinalIgnoreCase)
            .Take(MaxSuggestions)
            .ToList();
    }

    // ---- кандидаты: каталог + слияние истории + сироты ----

    /// <summary>Индекс каталога сироты: в конце при прочих равных.</summary>
    private const int NoCatalogIndex = int.MaxValue;

    private static List<ExerciseCandidate> BuildCandidates(
        IReadOnlyList<ExerciseSummary> history,
        IReadOnlyList<ExerciseCatalogEntry> catalog,
        string q)
    {
        // первое совпадение имени истории с полями записи каталога (амбивалентное
        // имя — первая по каталогу, ASC; раунд 1)
        int MatchCatalogIndex(string normalizedHistoryName)
        {
            for (var i = 0; i < catalog.Count; i++)
            {
                if (MatchesCatalogEntry(catalog[i], normalizedHistoryName))
                {
                    return i;
                }
            }

            return -1;
        }

        var setCounts = new int[catalog.Count];
        var mergedHistory = new HashSet<string>(StringComparer.Ordinal); // нормализованные имена истории, слитые в каталог
        foreach (var summary in history)
        {
            var hit = MatchCatalogIndex(Normalize(summary.Name));
            if (hit >= 0)
            {
                setCounts[hit] += summary.SetCount;
                mergedHistory.Add(Normalize(summary.Name));
            }
        }

        var candidates = new List<ExerciseCandidate>(catalog.Count + history.Count);
        for (var i = 0; i < catalog.Count; i++)
        {
            var entry = catalog[i];
            var fields = TextFields(entry);
            var (score, dice) = ScoreFields(q, fields);
            var isText = score >= ScoreThreshold;
            candidates.Add(new ExerciseCandidate(
                entry.Name,
                SetCount: setCounts[i],
                Origin: setCounts[i] > 0 ? ExerciseSuggestionOrigin.Merged : ExerciseSuggestionOrigin.Catalog,
                MuscleGroups: entry.MuscleGroup,
                TextFields: fields,
                Score: score,
                WinningDice: dice,
                IsMuscleTier: !isText && MuscleMatches(entry, q),
                CatalogIndex: i));
        }

        foreach (var summary in history)
        {
            if (mergedHistory.Contains(Normalize(summary.Name)))
            {
                continue; // слито в запись каталога — отдельно не показывается
            }

            // сирота: у истории нет muscle_group — мышечного яруса нет
            var (score, dice) = ScoreFields(q, [summary.Name]);
            if (score < ScoreThreshold)
            {
                continue; // порог общий, мышечный ярус — только у каталога
            }

            candidates.Add(new ExerciseCandidate(
                summary.Name,
                summary.SetCount,
                ExerciseSuggestionOrigin.History,
                [], // у сироты muscle_group нет — мышечного яруса и подписи нет
                [summary.Name],
                score,
                dice,
                IsMuscleTier: false,
                CatalogIndex: NoCatalogIndex));
        }

        return candidates;
    }

    private static IReadOnlyList<string> TextFields(ExerciseCatalogEntry entry) =>
        [entry.Name, entry.EnglishName, .. entry.Synonyms];

    /// <summary>Скор текста = max(Score по полям); Dice поля-победителя — max Dice
    /// среди полей, достигших максимума (раунд 2, п. 5 формулы).</summary>
    private static (double Score, double Dice) ScoreFields(string q, IReadOnlyList<string> fields)
    {
        var score = 0.0;
        foreach (var field in fields)
        {
            score = Math.Max(score, Score(q, field));
        }

        var dice = 0.0;
        foreach (var field in fields)
        {
            if (Math.Abs(Score(q, field) - score) > 1e-12)
            {
                continue;
            }

            dice = Math.Max(dice, Dice(q, field));
        }

        return (score, dice);
    }

    /// <summary>История узнаёт запись каталога по любому текстовому полю (нормализованно).</summary>
    private static bool MatchesCatalogEntry(ExerciseCatalogEntry entry, string normalizedHistoryName)
    {
        if (normalizedHistoryName.Length == 0)
        {
            return false;
        }

        return TextFields(entry).Any(field => Normalize(field) == normalizedHistoryName);
    }

    /// <summary>
    /// Мышечный ярус: текстового скора нет, но нормализованная непустая группа из
    /// MuscleGroup содержит запрос или содержит себя запросом (подстрока в обе
    /// стороны, ordinal; пустые группы не участвуют).
    /// </summary>
    private static bool MuscleMatches(ExerciseCatalogEntry entry, string q)
    {
        if (q.Length < MinQueryLength)
        {
            return false;
        }

        foreach (var group in entry.MuscleGroup)
        {
            var g = Normalize(group);
            if (g.Length > 0 && (g.Contains(q, StringComparison.Ordinal) || q.Contains(g, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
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

    /// <summary>Голый Dice — для tie-break'а по Dice поля-победителя (0 при коротком запросе).</summary>
    private static double Dice(string? query, string? candidate)
    {
        var q = Trigrams(Normalize(query ?? string.Empty));
        var c = Trigrams(Normalize(candidate ?? string.Empty));
        if (q.Count == 0 || c.Count == 0)
        {
            return 0;
        }

        return 2.0 * q.Count(c.Contains) / (q.Count + c.Count);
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