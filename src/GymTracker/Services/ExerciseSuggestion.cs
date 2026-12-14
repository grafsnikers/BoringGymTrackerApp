namespace GymTracker.Services;

/// <summary>
/// Откуда кандидат подсказки названия упражнения (тикет 14): нужно для
/// tie-break'а по частоте истории и для понимания, чей канон подставляется при тапе.
/// </summary>
public enum ExerciseSuggestionOrigin
{
    /// <summary>Только каталог — истории об упражнении нет.</summary>
    Catalog,

    /// <summary>Только история — сирота: в полях каталога не узнаётся.</summary>
    History,

    /// <summary>Слияние: имя истории узнаваемо в записи каталога (по любому полю);
    /// отображаемое имя — канон каталога, число подходов — сумма.</summary>
    Merged,
}

/// <summary>
/// Подсказка названия упражнения на /record — модель для UI (тикет 21, находка S7):
/// только то, что показывает страница. Скоринг-интернал наружу не отдаётся — он
/// живёт в <see cref="ExerciseCandidate"/>, который страница не видит: раньше
/// <c>Score</c>/<c>WinningDice</c>/<c>IsMuscleTier</c>/<c>CatalogIndex</c> были
/// публичными, и /record доставал мышечные группы сам —
/// <c>ExerciseCatalog.All[suggestion.CatalogIndex].MuscleGroup</c>, зная про
/// индексы каталога. Теперь подпись приходит готовой из самой подсказки.
/// </summary>
/// <param name="Display">Отображаемое имя = то, что тап подставляет в поле:
/// канон <see cref="ExerciseCatalogEntry.Name"/> для каталога и слияний, имя
/// истории — для сироты.</param>
/// <param name="SetCount">Число подходов: сумма слитых имён истории (каталог /
/// слияние) или собственное (сирота); 0 — истории нет.</param>
/// <param name="Origin">Происхождение кандидата.</param>
/// <param name="MuscleLabel">Подпись мышечных групп под названием — склеенные
/// группы записи каталога; у сироты (и у записи без групп) — пустая строка,
/// тогда подпись не рисуется.</param>
public sealed record ExerciseSuggestion(
    string Display,
    int SetCount,
    ExerciseSuggestionOrigin Origin,
    string MuscleLabel);

/// <summary>
/// Кандидат скоринга (внутренняя модель <see cref="ExerciseNameSuggest"/>):
/// подсказка плюс интернал ранжирования. Публична только проекция
/// <see cref="ToSuggestion"/> — страница с полами скоринга не знакома.
/// </summary>
/// <param name="Display">Отображаемое имя кандидата.</param>
/// <param name="SetCount">Число подходов (сумма при слиянии).</param>
/// <param name="Origin">Происхождение кандидата.</param>
/// <param name="MuscleGroups">Мышечные группы записи каталога (подпись UI);
/// у сироты — пусто.</param>
/// <param name="TextFields">Текстовые поля для EXACT-совпадения: у кандидата
/// каталога — Name, EnglishName и синонимы; у сироты — её имя.</param>
/// <param name="Score">max скора <see cref="ExerciseNameSuggest.Score"/> по
/// текстовым полям (без весов полей).</param>
/// <param name="WinningDice">Dice поля-победителя: max Dice среди полей,
/// достигших максимума скора; у мышечного яруса — 0.</param>
/// <param name="IsMuscleTier">Мышечный ярус: текстового скора ниже порога нет,
/// но MuscleGroup совпал с запросом подстрокой; строго ниже текстовых кандидатов.</param>
/// <param name="CatalogIndex">Индекс в <see cref="ExerciseCatalog.All"/>;
/// у сироты — <see cref="int.MaxValue"/> (в конце при прочих равных).</param>
internal sealed record ExerciseCandidate(
    string Display,
    int SetCount,
    ExerciseSuggestionOrigin Origin,
    IReadOnlyList<string> MuscleGroups,
    IReadOnlyList<string> TextFields,
    double Score,
    double WinningDice,
    bool IsMuscleTier,
    int CatalogIndex)
{
    /// <summary>Разделитель подписи мышечных групп: живёт здесь, а не на странице.</summary>
    private const string MuscleSeparator = " · ";

    /// <summary>Публичная проекция кандидата: только поля для UI.</summary>
    public ExerciseSuggestion ToSuggestion() =>
        new(Display, SetCount, Origin, string.Join(MuscleSeparator, MuscleGroups));
}