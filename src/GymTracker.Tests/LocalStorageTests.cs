using GymTracker.Services;
using Microsoft.JSInterop;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Общая обвязка localStorage (тикет 20, дубль S4): единый дом для
/// GitHubSettingsStore и ThemeStore. Семантика прежняя: пустое/пробельное —
/// null, значение тримится, недоступный interop не роняет приложение.
/// </summary>
public class LocalStorageTests
{
    private readonly FakeJsRuntime _js = new();

    [Fact]
    public async Task Get_MissingKey_ReturnsNull()
    {
        Assert.Null(await LocalStorage.GetAsync(_js, "gymtracker.token"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Get_EmptyOrWhitespace_ReturnsNull(string stored)
    {
        _js.Storage["k"] = stored;

        Assert.Null(await LocalStorage.GetAsync(_js, "k"));
    }

    [Fact]
    public async Task Get_TrimsValue()
    {
        _js.Storage["k"] = "  tok  ";

        Assert.Equal("tok", await LocalStorage.GetAsync(_js, "k"));
    }

    [Fact]
    public async Task Set_WritesValue()
    {
        await LocalStorage.SetAsync(_js, "k", "v");

        Assert.Equal("v", _js.Storage["k"]);
    }

    [Fact]
    public async Task Remove_DeletesKey()
    {
        _js.Storage["k"] = "v";

        await LocalStorage.RemoveAsync(_js, "k");

        Assert.False(_js.Storage.ContainsKey("k"));
    }

    [Fact]
    public async Task JsThrows_JsException_GetsSwallowed_GetReturnsNull()
    {
        var js = new ThrowingJsRuntime();

        Assert.Null(await LocalStorage.GetAsync(js, "k")); // приватный режим — не падаем
    }

    [Fact]
    public async Task JsThrows_JsException_SetAndRemove_Swallowed()
    {
        var js = new ThrowingJsRuntime();

        await LocalStorage.SetAsync(js, "k", "v"); // best-effort: настройка не сохранится
        await LocalStorage.RemoveAsync(js, "k"); // удалять нечего
    }

    /// <summary>Интероп, который бросает JSException: приватный режим / недоступный localStorage.</summary>
    private sealed class ThrowingJsRuntime : IJSRuntime
    {
        // BL0016 отключён на весь тип: заглушка намеренно бросает на каждом
        // вызове — так ведёт себя реальный interop при недоступном localStorage
#pragma warning disable BL0016
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new JSException("localStorage недоступен");

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
#pragma warning restore BL0016
    }
}