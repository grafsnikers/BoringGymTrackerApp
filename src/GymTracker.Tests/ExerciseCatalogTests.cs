using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// ExerciseCatalog — захардкоженный каталог упражнений (тикет 13): целость
/// транскрипции из `Exercise_list.json` (коммит a10c738, файл удалён из репо —
/// класс единственный источник). Чистая проверка: ни GitHub, ни DOM, ни
/// культуры машины.
/// </summary>
public class ExerciseCatalogTests
{
    // ---- целость каталога (критерии тикета 13) ----

    [Fact]
    public void All_HasExactly40Entries() =>
        Assert.Equal(40, ExerciseCatalog.All.Count);

    [Fact]
    public void All_HasNonEmptyNameAndEnglishName()
    {
        foreach (var entry in ExerciseCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.False(string.IsNullOrWhiteSpace(entry.EnglishName));
        }
    }

    [Fact]
    public void All_HasNoDuplicateNormalizedName()
    {
        var names = ExerciseCatalog.All
            .Select(e => e.Name.ToLowerInvariant().Trim())
            .ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void All_EntriesHaveSynonymsAndMuscleGroups()
    {
        // Транскрипция 1:1 из JSON: у каждой записи в источнике ровно 3 синонима
        // и не менее одной мышечной группы — потеря массива при переносе была бы
        // тихой (пустой список валиден по типу).
        foreach (var entry in ExerciseCatalog.All)
        {
            Assert.Equal(3, entry.Synonyms.Count);
            Assert.NotEmpty(entry.MuscleGroup);
        }
    }

    // ---- выборочная полевая сверка с JSON из коммита a10c738 ----

    [Fact]
    public void FirstEntry_IsBenchPress()
    {
        var first = ExerciseCatalog.All[0];
        Assert.Equal("Жим штанги лежа", first.Name);
        Assert.Equal("Bench Press", first.EnglishName);
        Assert.Equal(["Жим лежа", "Бенч пресс", "Жим штанги лежа на горизонтальной скамье"], first.Synonyms);
        Assert.Equal(["Грудь", "Трицепс", "Передняя дельта"], first.MuscleGroup);
    }

    [Fact]
    public void MiddleEntry_IsRomanianDeadlift()
    {
        // Позиция 20 (индекс 19) — середина списка в исходном порядке.
        var entry = ExerciseCatalog.All[19];
        Assert.Equal("Румынская тяга", entry.Name);
        Assert.Equal("Romanian Deadlift", entry.EnglishName);
        Assert.Equal(["Румынка", "Румынская становая", "РДЛ"], entry.Synonyms);
        Assert.Equal(["Бицепс бедра", "Ягодицы", "Спина"], entry.MuscleGroup);
    }

    [Fact]
    public void LastEntry_IsHammerStrengthPress()
    {
        var last = ExerciseCatalog.All[^1];
        Assert.Equal("Жим в тренажере Хаммер", last.Name);
        Assert.Equal("Hammer Strength Press", last.EnglishName);
        Assert.Equal(["Жим Хаммер", "Хаммер пресс", "Жим в рычажном тренажере"], last.Synonyms);
        Assert.Equal(["Грудь", "Трицепс", "Передняя дельта"], last.MuscleGroup);
    }
}