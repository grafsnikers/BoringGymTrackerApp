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
/// Кандидат подсказки названия упражнения на /record (тикет 14): единая модель
/// для кандидата из каталога и сироты из истории. Чистые данные — скоринг и
/// сортировка живут в <see cref="ExerciseNameSuggest"/>.
/// </summary>
/// <param name="Display">Отображаемое имя = то, что тап подставляет в поле:
/// канон <see cref="ExerciseCatalogEntry.Name"/> для каталога и слияний, имя
/// истории — для сироты.</param>
/// <param name="SetCount">Число подходов: сумма слитых имён истории (каталог /
/// слияние) или собственное (сирота); 0 — истории нет.</param>
/// <param name="Origin">Происхождение кандидата.</param>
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
public sealed record ExerciseSuggestion(
    string Display,
    int SetCount,
    ExerciseSuggestionOrigin Origin,
    IReadOnlyList<string> TextFields,
    double Score,
    double WinningDice,
    bool IsMuscleTier,
    int CatalogIndex);