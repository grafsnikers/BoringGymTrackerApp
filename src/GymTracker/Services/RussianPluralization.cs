namespace GymTracker.Services;

/// <summary>
/// Русское склонение числительных (тикет 20, дубль S1): «1 подход», «2 подхода»,
/// «5 подходов»; «1 упражнение», «2 упражнения», «5 упражнений».
/// Единый дом логики — страницы истории и упражнений зовут только сюда.
/// </summary>
public static class RussianPluralization
{
    /// <summary>«{count} {форма}»: форма зависит от count (mod 100 — 11–14 → many; mod 10 — 1 → one, 2–4 → few, иначе many).</summary>
    public static string Pluralize(int count, string one, string few, string many)
    {
        var mod100 = Math.Abs(count) % 100;
        var mod10 = Math.Abs(count) % 10;
        var form = mod100 is >= 11 and <= 14
            ? many
            : mod10 switch { 1 => one, 2 or 3 or 4 => few, _ => many };
        return $"{count} {form}";
    }
}