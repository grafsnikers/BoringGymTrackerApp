using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Единые настройки сериализации тренировок: camelCase, ISO-дата,
/// фиксированный порядок полей (порядок объявления свойств) —
/// round-trip детерминирован.
/// </summary>
public static class WorkoutJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        // кириллица в именах упражнений — как есть (UTF-8), без \uXXXX-экранирования
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    public static string Serialize(Workout workout) => JsonSerializer.Serialize(workout, Options);

    public static Workout? Deserialize(string json) => JsonSerializer.Deserialize<Workout>(json, Options);
}