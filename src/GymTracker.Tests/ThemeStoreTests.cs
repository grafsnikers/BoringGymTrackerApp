using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Тема в localStorage: ключ "gymtracker.theme", по умолчанию тёмная,
/// SetAsync применяет тему к документу. С тикета 21 наружу — <see cref="Theme"/>,
/// а в localStorage и JS-хелпер по-прежнему идёт имя нижним регистром
/// («dark» / «light»): формат не менялся, сохранения прежних версий читаются.
/// </summary>
public class ThemeStoreTests
{
    private readonly FakeJsRuntime _js = new();
    private readonly ThemeStore _store;

    public ThemeStoreTests() => _store = new ThemeStore(_js);

    [Fact]
    public async Task Get_ПустойLocalStorage_ТёмнаяПоУмолчанию()
    {
        Assert.Equal(Theme.Dark, await _store.GetAsync());
        Assert.Empty(_js.Storage); // чтение ничего не записывает
    }

    [Theory]
    [InlineData("light", Theme.Light)]
    [InlineData("dark", Theme.Dark)]
    public async Task Get_ВозвращаетСохранённуюТему(string stored, Theme expected)
    {
        _js.Storage[ThemeStore.StorageKey] = stored;
        Assert.Equal(expected, await _store.GetAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("solarized")]
    public async Task Get_НеизвестноеЗначение_ТёмнаяПоУмолчанию(string? stored)
    {
        if (stored is not null)
        {
            _js.Storage[ThemeStore.StorageKey] = stored;
        }

        Assert.Equal(Theme.Dark, await _store.GetAsync());
    }

    [Fact]
    public async Task Set_Light_СохраняетВLocalStorageИПрименяет()
    {
        await _store.SetAsync(Theme.Light);

        Assert.Equal("light", _js.Storage[ThemeStore.StorageKey]);
        Assert.Equal("light", _js.AppliedTheme);
        Assert.Equal(Theme.Light, await _store.GetAsync());
    }

    [Fact]
    public async Task Set_Dark_СохраняетВLocalStorageИПрименяет()
    {
        // сначала переключили на светлую — потом обратно
        await _store.SetAsync(Theme.Light);
        await _store.SetAsync(Theme.Dark);

        Assert.Equal("dark", _js.Storage[ThemeStore.StorageKey]);
        Assert.Equal("dark", _js.AppliedTheme);
    }

    [Fact]
    public async Task Set_ЗначениеВХранилище_ИмяТемыНижнимРегистром()
    {
        // контракт с ранним inline-скриптом index.html и CSS-селекторами
        // html[data-theme="light"]): enum — только внутри приложения
        await _store.SetAsync(Theme.Light);

        Assert.Equal(Theme.Light.ToString().ToLowerInvariant(), _js.Storage[ThemeStore.StorageKey]);
    }

    [Fact]
    public async Task ApplyAsync_ПередаетТемуВJS()
    {
        await _store.ApplyAsync(Theme.Light);
        Assert.Equal("light", _js.AppliedTheme);
    }
}