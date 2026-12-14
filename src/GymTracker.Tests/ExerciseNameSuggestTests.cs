using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// ExerciseNameSuggest — подсказки названий упражнений при вводе на /record.
/// Метрика тикета 09 (нормализация, триграммы + Dice с покрытием запроса, порог,
/// короткий ввод) и единый ранжированный список история + каталог по формуле
/// тикета 14 (кандидаты и слияние, EXACT по всем полям с tie-break'ом,
/// мышечный ярус, сортировочный конвейер, канон при тапе). Чистая логика:
/// ни GitHub, ни DOM, ни культуры машины; фикстуры истории повторяют обвязку
/// .scratch/suggest-14/sim (оракул — выводы out/fix-*.txt).
///
/// Два входа (тикет 21): публичный <c>Suggest</c> — то, что показывает страница
/// (имя, число подходов, происхождение, подпись мышечных групп); internal
/// <c>Rank</c> — те же кандидаты с интерналом скоринга (Score, WinningDice,
/// IsMuscleTier, CatalogIndex), им проверяется формула. Формула тикета 14
/// тикетом 21 не менялась — менялась только видимость её полей.
/// </summary>
public class ExerciseNameSuggestTests
{
    private static ExerciseSummary Summary(string name, int setCount = 1) =>
        new(name, setCount, new DateTime(2026, 12, 1));

    // ---- фикстуры истории (состав — как в обвязке suggest-14/sim) ----

    // base: «жим лежа» и «жим гантелей сидя» сливаются в записи каталога
    private static readonly ExerciseSummary[] Base =
    [
        Summary("жим лежа", 40),
        Summary("жим гантелей сидя", 7),
        Summary("приседания", 12),
        Summary("тяга верхнего блока", 3),
    ];

    private static readonly ExerciseSummary[] Dupes =
    [
        Summary("жим лежа", 20),
        Summary("жим штанги лежа", 10),
        Summary("присед", 7),
        Summary("Приседания", 5),
    ];

    private static readonly ExerciseSummary[] Orphans =
    [
        .. Base,
        Summary("жим дома", 5),
        Summary("гребной тренажер", 2),
    ];

    private static readonly ExerciseSummary[] Ambig =
    [
        Summary("жим гантелей вверх", 10),
        Summary("жим ногами", 8),
        Summary("жим лежа", 5),
    ];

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
        // транслитерация не нужна (тикет 14, раунд 1): символы как есть
        Assert.Equal("жим лёжа", ExerciseNameSuggest.Normalize("Жим Лёжа"));
    }

    // ---- скор (метрика тикета 09, заморожена тикетом 14) ----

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
    public void Score_EmptySide_IsZero()
    {
        Assert.Equal(0, ExerciseNameSuggest.Score("", "жим лежа"));
        Assert.Equal(0, ExerciseNameSuggest.Score(null, "жим лежа"));
        Assert.Equal(0, ExerciseNameSuggest.Score("жим", ""));
    }

    // ---- короткий ввод ----

    [Theory]
    [InlineData("ж")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Suggest_ShortQuery_NoSuggestions(string? query)
    {
        // каталог есть и без истории — короткий ввод не подсказывает ничего
        Assert.Empty(ExerciseNameSuggest.Suggest(Base, query));
        Assert.Empty(ExerciseNameSuggest.Suggest([], query));
    }

    [Fact]
    public void Suggest_TwoChars_SubstringFallback()
    {
        // «жи» — триграмм нет, работает Contains (тикет 09: скор не пустой)
        Assert.Contains("Жим штанги лежа", ExerciseNameSuggest.Suggest(Base, "жи").Select(s => s.Display));
    }

    [Fact]
    public void Suggest_TwoChars_NoTextMatch_MuscleTierOnly()
    {
        // «кв» — синтаксис формулы тикета 14 (п. 3: длина ≥ MinQueryLength)
        // допускает мышечный ярус уже с двух символов: «Квадрицепс» содержит
        // «кв» — записи квадрицепсной группы подсказываются. №1 — текстовый
        // Contains-хит («Разгибания НОГ»: «ног» внутри «кв»), ниже — мышечные
        var suggestions = ExerciseNameSuggest.Rank(Base, "кв");

        Assert.NotEmpty(suggestions);
        Assert.False(suggestions[0].IsMuscleTier);
        Assert.All(suggestions.Skip(1), s => Assert.True(s.IsMuscleTier));
        Assert.Contains("Приседания со штангой", suggestions.Select(s => s.Display));
    }

    [Fact]
    public void Suggest_TwoChars_MuscleTierBelowTextMatches()
    {
        // «сп» (оракул fix-sp.txt): №1 — текстовый Contains-хит «Гиперэкстензия»
        // (синоним «Разгибания спины»), ниже — мышечный ярус группы «Спина»
        var suggestions = ExerciseNameSuggest.Rank(Base, "сп");

        Assert.Equal("Гиперэкстензия", suggestions[0].Display);
        Assert.False(suggestions[0].IsMuscleTier);
        Assert.Contains("Тяга верхнего блока", suggestions.Select(s => s.Display));
        Assert.All(suggestions.Skip(1), s => Assert.True(s.IsMuscleTier));
    }

    // ---- EXACT по всем полям обоих источников ----

    [Fact]
    public void Suggest_ExactViaSynonym_SingleCanonical()
    {
        // «бенч пресс» — синоним «Жим штанги лежа» (оракул: EXACT)
        var only = Assert.Single(ExerciseNameSuggest.Suggest(Base, "бенч пресс"));
        Assert.Equal("Жим штанги лежа", only.Display);
        Assert.Equal(ExerciseSuggestionOrigin.Merged, only.Origin); // «жим лежа» 40 в истории
    }

    [Fact]
    public void Suggest_ExactViaEnglishName_Found()
    {
        var only = Assert.Single(ExerciseNameSuggest.Suggest(Base, "bench press"));
        Assert.Equal("Жим штанги лежа", only.Display);
    }

    [Fact]
    public void Suggest_ExactNormalizesCaseAndSpaces()
    {
        var only = Assert.Single(ExerciseNameSuggest.Suggest(Base, "  ЖИМ  ЛЕЖА "));
        Assert.Equal("Жим штанги лежа", only.Display); // канон каталога, не написание истории
    }

    [Fact]
    public void Suggest_ExactWithCatalogOnly_NoHistoryStillOne()
    {
        // история не загрузилась — EXACT работает от каталога
        var only = Assert.Single(ExerciseNameSuggest.Suggest([], "присед"));
        Assert.Equal("Приседания со штангой", only.Display);
    }

    [Fact]
    public void Suggest_ExactOrphan_SingleByOwnName()
    {
        // сирота истории участвует в EXACT (оракул: mechanics-exact-orphan)
        var only = Assert.Single(ExerciseNameSuggest.Suggest(Orphans, "жим дома"));
        Assert.Equal("жим дома", only.Display);
        Assert.Equal(ExerciseSuggestionOrigin.History, only.Origin);
        Assert.Equal(5, only.SetCount);
    }

    [Fact]
    public void Suggest_ExactAmbiguous_TieBreakSetCountThenCatalogIndex()
    {
        // «жим гантелей вверх» — синоним у двух записей (#11, #18). На base у #18
        // 7 подходов в истории, у #11 — 0: выше #18 (оракул fix: EXACT-AMBIGUOUS)
        var only = Assert.Single(ExerciseNameSuggest.Suggest(Base, "жим гантелей вверх"));
        Assert.Equal("Жим гантелей сидя", only.Display);

        // на ambig у «жим гантелей вверх» в истории 10 подходов — они капают на
        // первую по каталогу запись (#11): канон — она (оракул: 10 > 0)
        var ambigOnly = Assert.Single(ExerciseNameSuggest.Suggest(Ambig, "жим гантелей вверх"));
        Assert.Equal("Жим гантелей на наклонной скамье", ambigOnly.Display);
    }

    [Fact]
    public void Suggest_ExactAmbiguousEqualSets_TieBreakByCatalogIndex()
    {
        // «жим ногами» на base: EXACT-совпадение с полем записи #8, SetCount равны
        // (0/0 у кандидатов) — решает индекс каталога (оракул: EXACT «Жим ногами»)
        var only = Assert.Single(ExerciseNameSuggest.Rank(Base, "жим ногами"));
        Assert.Equal("Жим ногами", only.Display);
        Assert.Equal(8, only.CatalogIndex);
    }

    // ---- публичная проекция: что видит страница (тикет 21, находка S7) ----

    [Fact]
    public void Suggest_MuscleLabel_ПриходитИзПодсказки()
    {
        // подпись мышечных групп — поле самой подсказки: /record не знает ни
        // индексов каталога, ни того, как группы склеиваются в строку
        var merged = Assert.Single(
            ExerciseNameSuggest.Suggest(Base, "жим"), s => s.Display == "Жим штанги лежа");

        Assert.Equal("Грудь · Трицепс · Передняя дельта", merged.MuscleLabel);
    }

    [Fact]
    public void Suggest_Orphan_MuscleLabelПустой()
    {
        // у сироты muscle_group нет (истории он не знает) — подписи нет,
        // страница её не рисует
        var orphan = Assert.Single(
            ExerciseNameSuggest.Suggest(Orphans, "жим дом"),
            s => s.Origin == ExerciseSuggestionOrigin.History);

        Assert.Equal(string.Empty, orphan.MuscleLabel);
    }

    // ---- кандидаты: слияние, сироты ----

    [Fact]
    public void Suggest_MergesHistoryIntoCatalogCanonical()
    {
        // «жим» (base): №1 — «Жим штанги лежа» (merged: «жим лежа» 40 подходов,
        // канон каталога), затем SetCount → Dice (оракул fix-zhim-dbg.txt)
        var suggestions = ExerciseNameSuggest.Suggest(Base, "жим");

        Assert.Equal("Жим штанги лежа", suggestions[0].Display);
        Assert.Equal(40, suggestions[0].SetCount);
        Assert.Equal(ExerciseSuggestionOrigin.Merged, suggestions[0].Origin);
        Assert.Equal("Жим гантелей сидя", suggestions[1].Display);
        Assert.Equal(7, suggestions[1].SetCount);
    }

    [Fact]
    public void Suggest_MergesMultipleHistoryNames_SumsSetCounts()
    {
        // «жим лежа» 20 + «жим штанги лежа» 10 — оба узнают запись каталога:
        // один кандидат с суммой 30 (оракул fix-dupes-zhim.txt)
        var suggestions = ExerciseNameSuggest.Rank(Dupes, "жим");

        var bench = suggestions.Where(s => s.CatalogIndex == 0).ToList();
        var only = Assert.Single(bench);
        Assert.Equal("Жим штанги лежа", only.Display);
        Assert.Equal(30, only.SetCount);
        Assert.Equal(0, suggestions.ToList().IndexOf(only)); // №1 — выше прочих «жим…»
    }

    [Fact]
    public void Suggest_AmbiguousHistoryName_MergesIntoFirstCatalogEntry()
    {
        // «жим гантелей вверх» совпадает с полями двух записей — первая по
        // каталогу (#11 «Жим гантелей на наклонной скамье»); AMBIGUOUS-MERGE —
        // диагностика обвязки, в рантайме не логируется (раунд 1)
        var suggestions = ExerciseNameSuggest.Rank(Ambig, "жим");

        var merged = suggestions.Where(s => s.CatalogIndex == 11).ToList();
        var only = Assert.Single(merged);
        Assert.Equal("Жим гантелей на наклонной скамье", only.Display);
        Assert.Equal(10, only.SetCount); // слияние капаёт на первую запись
    }

    [Fact]
    public void Suggest_Orphan_SeparateCandidateWithoutMuscleTier()
    {
        // сирота «жим дома» (оракул fix-orphan-zh.txt): №3, свой SetCount,
        // мышечного яруса нет
        var suggestions = ExerciseNameSuggest.Rank(Orphans, "жим");

        var orphan = Assert.Single(suggestions, s => s.Origin == ExerciseSuggestionOrigin.History);
        Assert.Equal("жим дома", orphan.Display);
        Assert.Equal(5, orphan.SetCount);
        Assert.Equal(int.MaxValue, orphan.CatalogIndex);
        Assert.False(orphan.IsMuscleTier);
    }

    [Fact]
    public void Suggest_OrphanAboveMergedInFuzzyMode_AcceptedLimitation()
    {
        // «жим дом» (оракул fix-orphan-zhd.txt, принято владельцем, раунд 2):
        // сирота со скором 1.00 выше merged «Жим штанги лежа» (0.40/40)
        var suggestions = ExerciseNameSuggest.Suggest(Orphans, "жим дом");

        Assert.Equal("жим дома", suggestions[0].Display);
    }

    [Fact]
    public void Suggest_BelowThreshold_OrphanNotShown()
    {
        // сирота ниже порога — не подсказка (общий порог, мышечного яруса у истории нет):
        // общих триграмм у запроса и сироты нет (score 0), мышечного яруса у
        // сироты нет — сирота исчезает из подсказок
        var suggestions = ExerciseNameSuggest.Suggest([Summary("шланга", 3)], "кв");
        Assert.DoesNotContain(suggestions, s => s.Origin == ExerciseSuggestionOrigin.History);
    }

    // ---- мышечный ярус ----

    [Fact]
    public void Suggest_MuscleQuery_CatalogGroupBelowTextMatches()
    {
        // «грудь» (base, оракул fix-s3): 5 записей группы, merged (40 подх.) №1;
        // текстовых кандидатов нет — весь список мышечный ярус
        var suggestions = ExerciseNameSuggest.Rank(Base, "грудь");

        Assert.Equal(5, suggestions.Count);
        Assert.All(suggestions, s => Assert.True(s.IsMuscleTier));
        Assert.Equal(0, suggestions[0].Score);
        Assert.Equal("Жим штанги лежа", suggestions[0].Display);
        Assert.Equal(40, suggestions[0].SetCount); // слияние поднимает внутри яруса
        Assert.Contains("Отжимания на брусьях", suggestions.Select(s => s.Display));
    }

    [Fact]
    public void Suggest_Tricep_MatchesOracle_TopTwoSynonyms()
    {
        // «трицеп» (оракул s10-tricep.txt): топ-2 — записи каталога, чьи поля
        // полностью покрыты запросом (score 1.00); слоты 3–5 — триграммный шум
        // (known limitation тикета 14, принят
        // владельцем): здесь проверяем только ярусность и №1–2
        var suggestions = ExerciseNameSuggest.Rank(Base, "трицеп");

        Assert.Equal("Разгибания рук на блоке", suggestions[0].Display);
        Assert.Equal("Разгибания рук на блоке с канатом", suggestions[1].Display);
        Assert.All(suggestions, s => Assert.False(s.IsMuscleTier)); // кандидаты яруса уже в топе текстом
    }

    [Fact]
    public void Suggest_TierOrder_TextAlwaysAboveMuscle()
    {
        // «сп» (оракул fix-sp.txt): при смешанном списке текстовый кандидат выше
        // всех мышечных независимо от SetCount (merged «Тяга верхнего блока» 3
        // подходов — всё равно ниже «Гиперэкстензия» с Contains-скром 0.5)
        var suggestions = ExerciseNameSuggest.Rank(Base, "сп");

        var tiers = suggestions.Select(s => s.IsMuscleTier).ToList();
        Assert.Equal(tiers.OrderBy(t => t), tiers); // текст → мышечный, без перемешивания
    }

    // ---- сортировочный конвейер, лимит, tie-break ----

    [Fact]
    public void Suggest_AtMostFive()
    {
        // «жим» (base): текстовых кандидатов больше пяти — ровно MaxSuggestions
        var suggestions = ExerciseNameSuggest.Suggest(Base, "жим");
        Assert.Equal(ExerciseNameSuggest.MaxSuggestions, suggestions.Count);
    }

    [Fact]
    public void Suggest_FewCandidates_ShorterList()
    {
        // лимит — сверху, а не «разместить обязательно»: узкий запрос даёт меньше пяти
        var suggestions = ExerciseNameSuggest.Suggest(Base, "жим леха");
        Assert.InRange(suggestions.Count, 1, ExerciseNameSuggest.MaxSuggestions);
    }

    [Fact]
    public void Suggest_TieBreakBySetCount_ThenCatalogIndex_ThenName()
    {
        // «жим» (base): при equal Score (1.00) и равных SetCount=0 — по индексу
        // каталога (#4 «Жим штанги стоя» выше #8 «Жим ногами»)
        var suggestions = ExerciseNameSuggest.Suggest(Base, "жим");
        var standing = suggestions.First(s => s.Display == "Жим штанги стоя");
        var legPress = suggestions.First(s => s.Display == "Жим ногами");
        var order = suggestions.ToList();
        Assert.True(order.IndexOf(standing) < order.IndexOf(legPress));
    }

    [Fact]
    public void Suggest_TypoTolerated_TriclesTypoAboveOtherJims()
    {
        // «жим леха» (оракул s6): «Жим штанги лежа» 0.67 №1 — опечатка терпима,
        // триграммный скор выше, чем у прочих «жим…» (1.00 за счёт… EXACT? нет:
        // «жим леха» ≠ поле, скор 0.67 < 1.00 — но №1 по Dice-конвейеру не может
        // быть: проверка оракула — №1 «Жим штанги лежа»)
        var suggestions = ExerciseNameSuggest.Suggest(Base, "жим леха");
        Assert.Equal("Жим штанги лежа", suggestions[0].Display);
    }

    // ---- ограничение 09: «короткий запрос → длинное имя» ----

    [Fact]
    public void Suggest_Prefix_ReachesCatalogCanonical()
    {
        // критерий тикета 09 («жим» → «жим лежа») переживает переезд на каталог:
        // канон — «Жим штанги лежа»
        Assert.Equal("Жим штанги лежа", ExerciseNameSuggest.Suggest(Base, "жим")[0].Display);
    }

    [Fact]
    public void Suggest_UnrelatedQuery_Empty()
    {
        Assert.Empty(ExerciseNameSuggest.Suggest(Base, "шланга"));
    }

    // ---- связка с агрегацией истории (кандидаты — из тех же тренировок) ----

    [Fact]
    public void Suggest_FromLoadedHistory_MergesIntoCatalog()
    {
        // «жим лежа» (старая) и «ЖИМ лежа» (новая) — одно упражнение; источник
        // кандидатов тот же, что и у экранов просмотра: ExerciseHistory.ListExercises.
        // Канон — каталога (Q2 тикета 14), старые записи истории не мигрируются
        var workouts = new[]
        {
            Workout(new DateTime(2026, 11, 1), ("жим лежа", [(60m, 8)])),
            Workout(new DateTime(2026, 12, 10), ("ЖИМ лежа", [(70m, 5), (70m, 5)])),
        };
        var candidates = ExerciseHistory.ListExercises(workouts);

        var suggestions = ExerciseNameSuggest.Rank(candidates, "жим леха");
        var merged = Assert.Single(suggestions, s => s.CatalogIndex == 0);
        Assert.Equal("Жим штанги лежа", merged.Display); // канон каталога
        Assert.Equal(3, merged.SetCount);
        Assert.Equal(ExerciseSuggestionOrigin.Merged, merged.Origin);
    }

    [Fact]
    public void Suggest_HistoryNotLoaded_CatalogStillSuggests()
    {
        // загрузка тренировок не удалась / не завершилась — истории нет, но
        // подсказки из каталога работают как обычно (ограничение тикета 15)
        var suggestions = ExerciseNameSuggest.Suggest([], "жим");

        Assert.NotEmpty(suggestions);
        Assert.Equal("Жим штанги лежа", suggestions[0].Display);
        Assert.All(suggestions, s => Assert.Equal(0, s.SetCount));
        Assert.All(suggestions, s => Assert.Equal(ExerciseSuggestionOrigin.Catalog, s.Origin));
    }
}