using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// ExerciseNameSuggest — подсказки названий упражнений при вводе на /record
/// (тикет 09): нормализация, триграммы + Dice с покрытием запроса, порог показа,
/// короткий ввод (подстрочный fallback), дедупликация точного совпадения,
/// лимит 5 и tie-break по частоте использования. Чистая логика: ни GitHub,
/// ни DOM, ни культуры машины.
/// </summary>
public class ExerciseNameSuggestTests
{
    private static ExerciseSummary Summary(string name, int setCount = 1) =>
        new(name, setCount, new DateTime(2026, 12, 1));

    private static readonly ExerciseSummary Bench = Summary("жим лежа", 12);
    private static readonly ExerciseSummary BenchNarrow = Summary("жим узким хватом", 3);
    private static readonly ExerciseSummary Squat = Summary("приседания со штангой", 7);
    private static readonly ExerciseSummary Deadlift = Summary("тяга", 4);

    private static readonly ExerciseSummary[] History = [Bench, BenchNarrow, Squat, Deadlift];

    private static Workout Workout(DateTime date, params (string Name, (decimal Weight, int Reps)[] Sets)[] exercises) =>
        new()
        {
            Date = date,
            Exercises = exercises
                .Select(e => new Exercise
                {
                    Name = e.Name,
                    Sets = e.Sets.Select(s => new WorkoutSet { Weight = s.Weight, Reps = s.Reps }).ToList(),
                })
                .ToList(),
        };

    // ---- нормализация ----

    [Fact]
    public void Normalize_LowercasesTrimsAndCollapsesSpaces()
    {
        Assert.Equal("жим лежа", ExerciseNameSuggest.Normalize("  ЖИМ   ЛЕЖА "));
        Assert.Equal("жим лежа", ExerciseNameSuggest.Normalize("жим\tлежа"));
    }

    [Fact]
    public void Normalize_Empty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, ExerciseNameSuggest.Normalize(null));
        Assert.Equal(string.Empty, ExerciseNameSuggest.Normalize("   "));
    }

    [Fact]
    public void Normalize_KeepsUnicodeAsIs()
    {
        // транслитерация не нужна: интерфейс русский, символы как есть
        Assert.Equal("жим лёжа", ExerciseNameSuggest.Normalize("Жим Лёжа"));
    }

    // ---- скор ----

    [Fact]
    public void Score_ExactMatch_IsOne()
    {
        Assert.Equal(1.0, ExerciseNameSuggest.Score("жим лежа", "ЖИМ  ЛЕЖА"));
    }

    [Fact]
    public void Score_ShortQueryLongName_CoverageWins()
    {
        // голый Dice здесь 2·1/(1+6) ≈ 0,29 — ниже порога тикета; покрытие запроса
        // (запрос — начало знакомой фразы) должен давать высокий скор (решение тикета 09)
        Assert.Equal(1.0, ExerciseNameSuggest.Score("жим", "жим лежа"));
        Assert.Equal(1.0, ExerciseNameSuggest.Score("присед", "приседания со штангой"));
    }

    [Fact]
    public void Score_Typo_IsHighButNotExact()
    {
        var score = ExerciseNameSuggest.Score("жим леха", "жим лежа");
        Assert.InRange(score, ExerciseNameSuggest.ScoreThreshold, 0.99);
    }

    [Fact]
    public void Score_NoSharedTrigrams_IsZero()
    {
        Assert.Equal(0, ExerciseNameSuggest.Score("жим", "тяга"));
    }

    [Fact]
    public void Score_JustBelowThreshold_IsZeroOrLow()
    {
        // «жим стоя» против «жим лежа»: общие только «жим» и «им » — 0,333 < 0,34
        Assert.True(ExerciseNameSuggest.Score("жим стоя", "жим лежа") < ExerciseNameSuggest.ScoreThreshold);
    }

    [Fact]
    public void Score_EmptySide_IsZero()
    {
        Assert.Equal(0, ExerciseNameSuggest.Score("", "жим лежа"));
        Assert.Equal(0, ExerciseNameSuggest.Score(null, "жим лежа"));
        Assert.Equal(0, ExerciseNameSuggest.Score("жим", ""));
    }

    // ---- короткий ввод: подстрочный fallback ----

    [Theory]
    [InlineData("ж")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Suggest_ShortQuery_NoSuggestions(string? query)
    {
        Assert.Empty(ExerciseNameSuggest.Suggest(History, query));
    }

    [Fact]
    public void Suggest_TwoChars_SubstringFallback()
    {
        // «жи» — триграмм нет, работает Contains (тикет 09: скор не пустой)
        Assert.Contains("жим лежа", ExerciseNameSuggest.Suggest(History, "жи").Select(s => s.Name));
    }

    [Fact]
    public void Suggest_TwoChars_NoMatch_Empty()
    {
        Assert.Empty(ExerciseNameSuggest.Suggest(History, "кв"));
    }

    // ---- подбор кандидатов ----

    [Fact]
    public void Suggest_Prefix_FindsLongName()
    {
        // критерий тикета: «жим» → «жим лежа»
        var names = ExerciseNameSuggest.Suggest(History, "жим").Select(s => s.Name).ToList();
        Assert.Contains("жим лежа", names);
        Assert.Equal("жим лежа", names[0]);
    }

    [Fact]
    public void Suggest_TypoAndCase_Tolerated()
    {
        // критерий тикета: «ЖИМ ЛЕХА» → «жим лежа»
        var names = ExerciseNameSuggest.Suggest(History, "ЖИМ ЛЕХА").Select(s => s.Name).ToList();
        Assert.Equal("жим лежа", names.Single());
    }

    [Fact]
    public void Suggest_PrefixOfWord_FindsLongerName()
    {
        // критерий тикета: «присед» → «приседания со штангой»
        var names = ExerciseNameSuggest.Suggest(History, "присед").Select(s => s.Name).ToList();
        Assert.Equal("приседания со штангой", names.Single());
    }

    [Fact]
    public void Suggest_LeadingAndTrailingSpaces_Ignored()
    {
        Assert.Single(ExerciseNameSuggest.Suggest(History, "  жим лежа  "));
    }

    [Fact]
    public void Suggest_ExactMatch_SingleCanonicalSuggestion()
    {
        // дедупликация: совпало с существующим упражнением — одна подсказка,
        // каноническим написанием, без «похожих»
        var suggestions = ExerciseNameSuggest.Suggest(History, "ЖИМ   ЛЕЖА");
        var only = Assert.Single(suggestions);
        Assert.Equal("жим лежа", only.Name);
    }

    [Fact]
    public void Suggest_UnrelatedQuery_Empty()
    {
        Assert.Empty(ExerciseNameSuggest.Suggest(History, "шланга"));
    }

    [Fact]
    public void Suggest_JustBelowThreshold_Excluded()
    {
        // 0,333 < 0,34 — «жим стоя» не подсказываем, пока в истории только «жим лежа»
        Assert.Empty(ExerciseNameSuggest.Suggest([Bench], "жим стоя"));
    }

    [Fact]
    public void Suggest_EmptyHistory_Empty()
    {
        Assert.Empty(ExerciseNameSuggest.Suggest([], "жим"));
    }

    [Fact]
    public void Suggest_AtMostFive()
    {
        var many = Enumerable.Range(1, 9).Select(i => Summary($"жим лежа вариант {i}", i)).ToList();

        var suggestions = ExerciseNameSuggest.Suggest(many, "жим леха");

        Assert.Equal(ExerciseNameSuggest.MaxSuggestions, suggestions.Count);
    }

    [Fact]
    public void Suggest_TieBreakByFrequency()
    {
        // одинаковый скор — впереди то, чем пользуются чаще (число подходов)
        var rarely = Summary("жим лежа", 1);
        var often = Summary("жим лежа", 9);

        var suggestions = ExerciseNameSuggest.Suggest([rarely, often], "жим леха");

        Assert.Equal(9, suggestions.First().SetCount); // чаще используемое — впереди
    }

    [Fact]
    public void Suggest_TieBreakByName()
    {
        // скор и частота равны — по имени (без учёта регистра)
        var a = Summary("жим лежа", 5);
        var b = Summary("жим узким хватом", 5);

        var suggestions = ExerciseNameSuggest.Suggest([b, a], "жим");

        Assert.Equal(
            new[] { "жим лежа", "жим узким хватом" },
            suggestions.Select(s => s.Name).ToList());
    }

    [Fact]
    public void Suggest_ScoresDescending()
    {
        // «жим леха» ближе к «жим лежа» (опечатка в суффиксе), чем к «жим узким хватом»
        var suggestions = ExerciseNameSuggest.Suggest([BenchNarrow, Bench], "жим леха");

        Assert.Equal("жим лежа", suggestions.First().Name);
    }

    // ---- связка с агрегацией истории (кандидаты — из тех же тренировок) ----

    [Fact]
    public void Suggest_FromLoadedHistory_UsesCanonicalLatestSpelling()
    {
        // «жим лежа» (старая) и «Жим лежа» (новая) — одно упражнение; источник
        // кандидатов тот же, что и у экранов просмотра: ExerciseHistory.ListExercises
        var workouts = new[]
        {
            Workout(new DateTime(2026, 11, 1), ("жим лежа", [(60m, 8)])),
            Workout(new DateTime(2026, 12, 10), ("ЖИМ лежа", [(70m, 5), (70m, 5)])),
        };
        var candidates = ExerciseHistory.ListExercises(workouts);

        var only = Assert.Single(ExerciseNameSuggest.Suggest(candidates, "жим леха"));
        Assert.Equal("ЖИМ лежа", only.Name); // написание из самой свежей тренировки
        Assert.Equal(3, only.SetCount);
    }

    [Fact]
    public void Suggest_HistoryNotLoaded_NoCandidates()
    {
        // загрузка тренировок не удалась / не завершилась — подсказок просто нет
        Assert.Empty(ExerciseNameSuggest.Suggest([], "жим"));
    }
}