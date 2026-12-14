using System.Text;
using GymTracker.Services;

namespace Suggest14Sim;

/// <summary>
/// одноразовая симуляция формулы скоринга подсказок (тикет 14, grilling-раунд 1).
/// Формула — строго по спецификации; нормализация и текстовый скор берутся из
/// реального <see cref="ExerciseNameSuggest"/>, каталог — из реального
/// <see cref="ExerciseCatalog"/>. Триграммы и Dice продублированы локально,
/// потому что ExerciseNameSuggest.Trigrams приватен.
/// </summary>
internal static class Suggest14
{
    /// <summary>LastDate — заглушка (дата в формуле не участвует).</summary>
    private static readonly DateTime DummyDate = new(2026, 1, 1);

    public static IReadOnlyList<ExerciseSummary> Fixture(string name) => name switch
    {
        "base" =>
        [
            new("жим лежа", 40, DummyDate),
            new("жим гантелей сидя", 7, DummyDate),
            new("приседания", 12, DummyDate),
            new("тяга верхнего блока", 3, DummyDate),
        ],
        "dupes" =>
        [
            new("жим лежа", 20, DummyDate),
            new("жим штанги лежа", 10, DummyDate),
            new("присед", 7, DummyDate),
            new("Приседания", 5, DummyDate),
        ],
        "orphans" =>
        [
            new("жим лежа", 40, DummyDate),
            new("жим гантелей сидя", 7, DummyDate),
            new("приседания", 12, DummyDate),
            new("тяга верхнего блока", 3, DummyDate),
            new("жим дома", 5, DummyDate),
            new("гребной тренажер", 2, DummyDate),
        ],
        "ambig" =>
        [
            new("жим гантелей вверх", 10, DummyDate),
            new("жим ногами", 8, DummyDate),
            new("жим лежа", 5, DummyDate),
        ],
        "empty" => [],
        _ => throw new ArgumentException($"Неизвестная фикстура: {name}. Допустимо: base|dupes|orphans|ambig|empty."),
    };

    public static Report Run(string query, string fixture) => Suggest(query, Fixture(fixture));

    private sealed record Candidate(
        string Display,
        string Origin,
        string TextFieldsKey,
        double Score,
        double Dice,
        int SetCount,
        bool IsMuscle,
        bool IsOrphan,
        int CatalogIndex);

    public sealed record Report(string Query, string Fixture, IReadOnlyList<string> Lines);

    public static Report Suggest(string? query, IReadOnlyList<ExerciseSummary> history)
    {
        var q = ExerciseNameSuggest.Normalize(query);
        var catalog = ExerciseCatalog.All;
        var lines = new List<string> { $"QUERY: {query}", $"FIXTURE: {DescribeHistory(history)}" };

        // Короткий ввод: подсказок нет (MinQueryLength, тикет 09)
        if (q.Length < ExerciseNameSuggest.MinQueryLength)
        {
            lines.Add("TOTAL: 0");
            return new Report(query ?? string.Empty, DescribeHistory(history), lines);
        }

        // ---- Кандидаты и слияние ----
        var catalogSets = new int[catalog.Count];
        var merged = new Dictionary<string, List<int>>(StringComparer.Ordinal); // нормализованное имя истории -> индексы каталога
        var orphans = new List<ExerciseSummary>();

        foreach (var summary in history)
        {
            var h = ExerciseNameSuggest.Normalize(summary.Name);
            var hitIndex = -1;
            for (var i = 0; i < catalog.Count; i++)
            {
                if (Matches(catalog[i], h))
                {
                    hitIndex = i;
                    break;
                }
            }

            if (hitIndex >= 0)
            {
                catalogSets[hitIndex] += summary.SetCount;
                if (!merged.TryGetValue(h, out var indices))
                {
                    indices = [];
                    merged[h] = indices;
                }

                indices.Add(hitIndex);
            }
            else
            {
                orphans.Add(summary);
            }
        }

        // ---- Кандидаты каталога ----
        var candidates = new List<Candidate>();
        for (var i = 0; i < catalog.Count; i++)
        {
            var entry = catalog[i];
            var fields = new List<string> { entry.Name, entry.EnglishName };
            fields.AddRange(entry.Synonyms);
            var score = TextScore(q, fields);
            var isText = score >= ExerciseNameSuggest.ScoreThreshold;
            var isMuscle = !isText && MuscleMatches(entry, q);
            candidates.Add(new Candidate(
                Display: entry.Name,
                Origin: merged.Any(kv => kv.Value.Contains(i)) ? "merged" : "catalog",
                TextFieldsKey: string.Join('\u0001', fields),
                Score: score,
                Dice: DiceOf(q, fields, score),
                SetCount: catalogSets[i],
                IsMuscle: isMuscle,
                IsOrphan: false,
                CatalogIndex: i));
        }

        // ---- Сироты ----
        foreach (var orphan in orphans)
        {
            var score = TextScore(q, [orphan.Name]);
            if (score < ExerciseNameSuggest.ScoreThreshold)
            {
                continue; // текстовый порог общий, мышечный ярус — только каталог
            }

            candidates.Add(new Candidate(
                Display: orphan.Name,
                Origin: "history",
                TextFieldsKey: orphan.Name,
                Score: score,
                Dice: DiceOf(q, [orphan.Name], score),
                SetCount: orphan.SetCount,
                IsMuscle: false,
                IsOrphan: true,
                CatalogIndex: int.MaxValue));
        }

        // ---- Точное совпадение (после построения кандидатов, до скоринга): одна подсказка каноническим написанием ----
        // Контракт тикета 14 (раунды 1–2): запрос равен Name / синониму / EnglishName
        // ЛЮБОГО кандидата, включая сирот. При совпадении с несколькими — tie-break
        // (решение владельца, раунд 2): SetCount DESC (выше тот, что с историей),
        // затем индекс каталога, затем имя; случай помечается строкой EXACT-AMBIGUOUS.
        var exact = candidates
            .Where(c => c.TextFieldsKey.Split('\u0001').Any(f => ExerciseNameSuggest.Normalize(f) == q))
            .OrderByDescending(c => c.SetCount)
            .ThenBy(c => c.CatalogIndex)
            .ThenBy(c => c.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (exact.Count > 0)
        {
            if (exact.Count > 1)
            {
                lines.Add("EXACT-AMBIGUOUS: запрос совпал с полями нескольких кандидатов: " +
                    string.Join(" | ", exact.Select(c => $"#{c.CatalogIndex} {c.Display}")));
            }

            lines.Add($"EXACT: {exact[0].Display}");
            lines.Add("TOTAL: 1");
            return new Report(query ?? string.Empty, DescribeHistory(history), lines);
        }

        // ---- Сортировка ----
        var sorted = candidates
            .Where(c => c.IsMuscle || c.Score >= ExerciseNameSuggest.ScoreThreshold)
            .OrderBy(c => c.IsMuscle ? 1 : 0)
            .ThenByDescending(c => c.IsMuscle ? 0 : c.Score)
            .ThenByDescending(c => c.SetCount)
            .ThenByDescending(c => c.IsMuscle ? 0 : c.Dice)
            .ThenBy(c => c.CatalogIndex)
            .ThenBy(c => c.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var shown = sorted.Take(ExerciseNameSuggest.MaxSuggestions).ToList();
        lines.AddRange(shown.Select((c, n) =>
            $"{n + 1}. {c.Display} | origin={c.Origin} | tier={(c.IsMuscle ? "muscle" : "text")} | " +
            $"score={ScoreValue(c):F2} | dice={(c.IsMuscle ? 0 : c.Dice):F2} | sets={c.SetCount}"));
        lines.Add($"TOTAL: {shown.Count}");
        return new Report(query ?? string.Empty, DescribeHistory(history), lines);

        static double ScoreValue(Candidate c) => c.IsMuscle ? 0 : c.Score;
    }

    /// <summary>Скор текста = max(ExerciseNameSuggest.Score(query, field)) по полям.</summary>
    private static double TextScore(string q, IReadOnlyList<string> fields)
    {
        var max = 0.0;
        foreach (var field in fields)
        {
            max = Math.Max(max, ExerciseNameSuggest.Score(q, field));
        }

        return max;
    }

    /// <summary>Dice поля-победителя: если максимум достигнут несколькими полями — max Dice.</summary>
    private static double DiceOf(string q, IReadOnlyList<string> fields, double maxScore)
    {
        var best = 0.0;
        foreach (var field in fields)
        {
            if (Math.Abs(ExerciseNameSuggest.Score(q, field) - maxScore) > 1e-12)
            {
                continue;
            }

            best = Math.Max(best, Dice(q, field));
        }

        return best;
    }

    private static bool Matches(ExerciseCatalogEntry entry, string normalizedHistoryName)
    {
        if (ExerciseNameSuggest.Normalize(entry.Name) == normalizedHistoryName
            || ExerciseNameSuggest.Normalize(entry.EnglishName) == normalizedHistoryName)
        {
            return true;
        }

        foreach (var synonym in entry.Synonyms)
        {
            if (ExerciseNameSuggest.Normalize(synonym) == normalizedHistoryName)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Мышечный ярус: нет ни одного текстового скора >= порога, но есть группа,
    /// совпадающая с запросом подстрокой в любую сторону; запрос длиной >= 2.</summary>
    private static bool MuscleMatches(ExerciseCatalogEntry entry, string q)
    {
        if (q.Length < 2)
        {
            return false;
        }

        foreach (var group in entry.MuscleGroup)
        {
            var g = ExerciseNameSuggest.Normalize(group);
            if (g.Length > 0 && (g.Contains(q, StringComparison.Ordinal) || q.Contains(g, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    // ---- Локальная копия приватной триграммной метрики ExerciseNameSuggest ----

    private static HashSet<string> Trigrams(string value)
    {
        var trigrams = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i + 3 <= value.Length; i++)
        {
            trigrams.Add(value.Substring(i, 3));
        }

        return trigrams;
    }

    private static double Dice(string q, string candidate)
    {
        var a = Trigrams(ExerciseNameSuggest.Normalize(q));
        var b = Trigrams(ExerciseNameSuggest.Normalize(candidate));
        if (a.Count == 0 || b.Count == 0)
        {
            return 0;
        }

        var shared = a.Count(b.Contains);
        return 2.0 * shared / (a.Count + b.Count);
    }

    private static string DescribeHistory(IReadOnlyList<ExerciseSummary> history)
    {
        // имя фикстуры по составу (LastDate во всех фикстурах одинаковый) — для строки FIXTURE
        if (history.Count == 0)
        {
            return "empty";
        }

        if (history.Any(s => s.SetCount == 20)) // dupes: ("жим лежа", 20)
        {
            return "dupes";
        }

        if (history.Any(s => s.Name == "жим гантелей вверх")) // ambig: амбивалентные имена истории
        {
            return "ambig";
        }

        return history.Any(s => s.Name == "жим дома" || s.Name == "гребной тренажер") ? "orphans" : "base";
    }

    /// <summary>Отладка: все кандидаты до усечения и AMBIGUOUS-MERGE.</summary>
    public static Report SuggestWithDebug(string? query, IReadOnlyList<ExerciseSummary> history)
    {
        var report = Suggest(query, history);
        var lines = new List<string>(report.Lines);
        var q = ExerciseNameSuggest.Normalize(query);

        if (q.Length >= ExerciseNameSuggest.MinQueryLength)
        {
            var catalog = ExerciseCatalog.All;
            var debugLines = new List<string>();

            for (var i = 0; i < catalog.Count; i++)
            {
                var entry = catalog[i];
                var fields = new List<string> { entry.Name, entry.EnglishName };
                fields.AddRange(entry.Synonyms);
                var score = TextScore(q, fields);
                var muscle = MuscleMatches(entry, q);
                var isTextDbg = score >= ExerciseNameSuggest.ScoreThreshold;
                var origin = !isTextDbg && muscle ? "muscle" : isTextDbg ? "text" : "below";
                debugLines.Add($"CANDIDATE [{origin}] #{i} {entry.Name} | score={score:F2} | dice={DiceOf(q, fields, score):F2}");
            }

            foreach (var summary in history)
            {
                var h = ExerciseNameSuggest.Normalize(summary.Name);
                var score = TextScore(q, [summary.Name]);
                var isOrphan = !catalog.Any(e => Matches(e, h));
                if (isOrphan)
                {
                    debugLines.Add($"CANDIDATE [{(score >= ExerciseNameSuggest.ScoreThreshold ? "text" : "below")}] orphan {summary.Name} | score={score:F2} | dice={DiceOf(q, [summary.Name], score):F2} | sets={summary.SetCount}");
                }
            }

            lines.Add("--- DEBUG: all candidates (before sort/truncate) ---");
            lines.AddRange(debugLines);

            var ambiguous = new List<string>();
            foreach (var summary in history)
            {
                var h = ExerciseNameSuggest.Normalize(summary.Name);
                var hits = new List<int>();
                for (var i = 0; i < catalog.Count; i++)
                {
                    if (Matches(catalog[i], h))
                    {
                        hits.Add(i);
                    }
                }

                if (hits.Count > 1)
                {
                    ambiguous.Add($"AMBIGUOUS-MERGE: история «{summary.Name}» -> записи [{string.Join(", ", hits)}]: {string.Join(" | ", hits.Select(i => catalog[i].Name))}; взята первая #{hits[0]}");
                }
            }

            lines.AddRange(ambiguous);
        }

        return new Report(report.Query, report.Fixture, lines);
    }
}
