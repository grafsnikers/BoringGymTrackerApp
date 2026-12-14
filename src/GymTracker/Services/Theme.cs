namespace GymTracker.Services;

/// <summary>
/// Тема оформления (тикет 21, находка S6 — primitive obsession): раньше тема
/// жила как пара строковых констант <c>ThemeStore.Dark</c> / <c>Light</c>, и
/// опечатка в строке компиляцией не ловилась. В localStorage и в аргумент
/// JS-хелпера по-прежнему идёт имя нижним регистром («dark» / «light») —
/// формат не менялся, старые сохранения читаются как раньше.
/// </summary>
public enum Theme
{
    /// <summary>Тёмная — по умолчанию.</summary>
    Dark,

    /// <summary>Светлая.</summary>
    Light,
}