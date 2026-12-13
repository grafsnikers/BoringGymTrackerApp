using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Тема в localStorage: ключ "gymtracker.theme", по умолчанию тёмная,
/// SetAsync нормализует значение и применяет тему к документу.
/// </summary>
public class ThemeStoreTests
{
    private readonly FakeJsRuntime _js = new();
    private readonly ThemeStore _store;

    public ThemeStoreTests() => _store = new ThemeStore(_js);

    [Fact]
    public async Task Get_ПустойLocalStorage_ТёмнаяПоУмолчанию()
    {
        Assert.Equal(ThemeStore.Dark, await _store.GetAsync());
        Assert.Empty(_js.Storage); // чтение ничего не записывает
    }

    [Theory]
    [InlineData(ThemeStore.Light)]
    [InlineData(ThemeStore.Dark)]
    public async Task Get_ВозвращаетСохранённуюТему(string theme)
    {
        _js.Storage[ThemeStore.StorageKey] = theme;
        Assert.Equal(theme, await _store.GetAsync());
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

        Assert.Equal(ThemeStore.Dark, await _store.GetAsync());
    }

    [Fact]
    public async Task Set_Light_СохраняетВLocalStorageИПрименяет()
    {
        await _store.SetAsync(ThemeStore.Light);

        Assert.Equal(ThemeStore.Light, _js.Storage[ThemeStore.StorageKey]);
        Assert.Equal(ThemeStore.Light, _js.AppliedTheme);
        Assert.Equal(ThemeStore.Light, await _store.GetAsync());
    }

    [Fact]
    public async Task Set_Dark_СохраняетВLocalStorageИПрименяет()
    {
        // сначала переключили на светлую — потом обратно
        await _store.SetAsync(ThemeStore.Light);
        await _store.SetAsync(ThemeStore.Dark);

        Assert.Equal(ThemeStore.Dark, _js.Storage[ThemeStore.StorageKey]);
        Assert.Equal(ThemeStore.Dark, _js.AppliedTheme);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("не-тема")]
    public async Task Set_НеизвестноеЗначение_НормализуетВТёмную(string? theme)
    {
        await _store.SetAsync(theme!);

        Assert.Equal(ThemeStore.Dark, _js.Storage[ThemeStore.StorageKey]);
        Assert.Equal(ThemeStore.Dark, _js.AppliedTheme);
    }

    [Fact]
    public async Task ApplyAsync_ПередаетТемуВJS()
    {
        await _store.ApplyAsync(ThemeStore.Light);
        Assert.Equal(ThemeStore.Light, _js.AppliedTheme);
    }
}