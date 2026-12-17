using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// WorkoutDraft — черновик правки сохранённой тренировки (тикет 04 карты
/// .scratch/workout-editing, решения тикета 01): клон открытой тренировки,
/// четыре операции (числа сета, удаление сета, переименование, удаление
/// упражнения), HasChanges (любое расхождение с исходной копией), валидация
/// (вес ≥ 0, повторы ≥ 1, имя непустое, дубль имени — только против нового
/// имени, без учёта регистра и крайних пробелов). Объекты кэша GitHubClient
/// не мутируются: источник — только клон.
/// </summary>
public class WorkoutDraftTests
{
    private static Workout Workout(params (string Name, (decimal, int)[] Sets)[] exercises) => new()
    {
        Date = new DateTime(2026, 12, 15),
        Exercises = exercises
            .Select(e => new Exercise
            {
                Name = e.Name,
                Sets = e.Sets.Select(s => new WorkoutSet { Weight = s.Item1, Reps = s.Item2 }).ToList(),
            })
            .ToList(),
    };

    // ---- срез 1: клон и HasChanges ----

    [Fact]
    public void Ctor_DoesNotMutateSource()
    {
        var source = Workout(("Жим лёжа", [(60m, 8)]));
        var draft = new WorkoutDraft(source);

        draft.SetSet(0, 0, 70m, 10);

        Assert.Equal(60m, source.Exercises[0].Sets[0].Weight);
        Assert.Equal(8, source.Exercises[0].Sets[0].Reps);
    }

    [Fact]
    public void HasChanges_FalseRightAfterCreate()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        Assert.False(draft.HasChanges);
    }

    [Fact]
    public void HasChanges_TrueAfterSetEdit()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        draft.SetSet(0, 0, 60m, 9);

        Assert.True(draft.HasChanges);
    }

    [Fact]
    public void HasChanges_FalseWhenSetToSameValues()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        draft.SetSet(0, 0, 60m, 8);

        Assert.False(draft.HasChanges);
    }

    // ---- срез 2: удаления ----

    [Fact]
    public void RemoveSet_DropsOnlyThatSet()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8), (60m, 8), (65, 5)])));

        draft.RemoveSet(0, 1);

        Assert.Equal([(60m, 8), (65m, 5)], Sets(draft, 0));
        Assert.True(draft.HasChanges);
    }

    [Fact]
    public void RemoveExercise_DropsExerciseWithSets()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)]), ("Приседания", [(80m, 5)])));

        draft.RemoveExercise(0);

        Assert.Equal(["Приседания"], draft.Workout.Exercises.Select(e => e.Name));
        Assert.True(draft.HasChanges);
    }

    [Fact]
    public void RemoveLastExercise_LeavesEmptyWorkout()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        draft.RemoveExercise(0);

        Assert.Empty(draft.Workout.Exercises);
        Assert.True(draft.HasChanges);
    }

    // ---- срез 3: переименование и валидация ----

    [Fact]
    public void Rename_ChangesNameAndMarksChanges()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        draft.Rename(0, "Жим штанги лежа");

        Assert.Equal("Жим штанги лежа", draft.Workout.Exercises[0].Name);
        Assert.True(draft.HasChanges);
        Assert.Empty(draft.Errors);
    }

    [Fact]
    public void Errors_EmptyName()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        draft.Rename(0, "   ");

        var error = Assert.Single(draft.Errors);
        Assert.Equal(0, error.ExerciseIndex);
        Assert.Null(error.SetIndex);
    }

    [Fact]
    public void Errors_DuplicateNameAgainstNewNameOnly()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)]), ("Приседания", [(80m, 5)])));

        // новое имя дублирует соседнее упражнение без учёта регистра и пробелов
        draft.Rename(1, "  Жим   ЛЁЖа ");

        var error = Assert.Single(draft.Errors);
        Assert.Equal(1, error.ExerciseIndex);
        Assert.Null(error.SetIndex);
    }

    [Fact]
    public void Errors_LegacyDuplicateInFileDoesNotBlock()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)]), ("жим лёжа", [(80m, 5)])));

        Assert.Empty(draft.Errors);
    }

    [Fact]
    public void Errors_BoundariesOnSetValues()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        draft.SetSet(0, 0, -1m, 0);

        Assert.Equal(2, draft.Errors.Count);
        Assert.All(draft.Errors, e => Assert.Equal(0, e.SetIndex));
    }

    [Fact]
    public void Errors_EmptyInCleanDraft()
    {
        var draft = new WorkoutDraft(Workout(("Жим лёжа", [(60m, 8)])));

        Assert.Empty(draft.Errors);
    }

    private static List<(decimal, int)> Sets(WorkoutDraft draft, int exerciseIndex) =>
        draft.Workout.Exercises[exerciseIndex].Sets
            .Select(s => (s.Weight, s.Reps))
            .ToList();
}