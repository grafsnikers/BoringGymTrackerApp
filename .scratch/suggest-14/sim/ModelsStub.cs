// Заглушки GymTracker.Models только для того, чтобы скомпилировался реальный
// ExerciseHistory.cs (нужен ради record ExerciseSummary, объявленного там же).
// На формулу тикета 14 ExerciseHistory не влияет: симуляция использует только ExerciseSummary.
// Реальные типы в src/GymTracker/Models не меняются и здесь не участвуют.
namespace GymTracker.Models;

public sealed class Workout
{
    public DateTime Date { get; set; }
    public List<Exercise> Exercises { get; } = [];
}

public sealed class Exercise
{
    public string Name { get; set; } = string.Empty;
    public List<WorkoutSet> Sets { get; } = [];
}

public sealed class WorkoutSet
{
    public decimal Weight { get; set; }
    public int Reps { get; set; }
}
