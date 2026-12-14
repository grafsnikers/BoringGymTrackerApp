using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Тикет 19 (находка S10): цвет фона темы захардкожен в трёх местах —
/// app.css (источник истины, `--bg`), index.html (meta theme-color + inline-скрипт
/// темы до загрузки Blazor) и manifest.webmanifest (background_color/theme_color).
/// Копии неизбежны: HTML и манифест не видят CSS-переменные. Этот тест защищает
/// их от рассинхрона при смене палитры — при правке `--bg` в app.css тест падает
/// и напоминает обновить index.html и манифест. Файлы читаются из директории
/// проекта (обход от AppContext.BaseDirectory вверх), сеть не нужна.
/// </summary>
public class ThemeColorSyncTests
{
    private const string WwwRoot = "src/GymTracker/wwwroot";

    private static string ReadProjectFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException(
            $"Файл не найден при обходе от {AppContext.BaseDirectory}: {relativePath}");
    }

    /// <summary>Парсит `--bg` из app.css: тёмная — из :root, светлая — из блока светлой темы.</summary>
    private static (string Dark, string Light) BackgroundColorsFromCss()
    {
        var css = ReadProjectFile(Path.Combine(WwwRoot, "css", "app.css"));
        var matches = Regex.Matches(css, @"--bg:\s*(#[0-9a-fA-F]{6})");
        Assert.Equal(2, matches.Count); // ровно две темы: :root и html[data-theme="light"]

        var lightBlockIndex = css.IndexOf("html[data-theme=\"light\"]", StringComparison.Ordinal);
        Assert.True(lightBlockIndex > 0, "В app.css не найден блок светлой темы.");

        var dark = matches[0].Groups[1].Value;
        var light = matches[1].Groups[1].Value;
        var darkIndex = matches[0].Index;
        var lightIndex = matches[1].Index;

        // тёмный --bg — в :root (до блока светлой темы), светлый — после
        Assert.True(darkIndex < lightBlockIndex, "Первый --bg должен быть тёмной темы (:root).");
        Assert.True(lightIndex > lightBlockIndex, "Второй --bg должен быть светлой темы.");

        return (dark, light);
    }

    private static string Lower(string hex) => hex.ToLowerInvariant();

    [Fact]
    public void IndexHtml_ThemeColors_MatchAppCssBackgrounds()
    {
        var (dark, light) = BackgroundColorsFromCss();
        dark = Lower(dark);
        light = Lower(light);

        var html = Lower(ReadProjectFile(Path.Combine(WwwRoot, "index.html")));

        // meta theme-color — стартовое (тёмное) значение фона
        Assert.Contains($"name=\"theme-color\" content=\"{dark}\"", html);

        // inline-скрипт applyTheme переключает meta между светлым и тёмным фоном
        Assert.Contains($"'{light}' : '{dark}'", html);
    }

    [Fact]
    public void Manifest_Colors_MatchDarkBackground()
    {
        var (dark, _) = BackgroundColorsFromCss();
        dark = Lower(dark);

        using var doc = JsonDocument.Parse(ReadProjectFile(Path.Combine(WwwRoot, "manifest.webmanifest")));
        var root = doc.RootElement;

        Assert.Equal(dark, root.GetProperty("background_color").GetString()!.ToLowerInvariant());
        Assert.Equal(dark, root.GetProperty("theme_color").GetString()!.ToLowerInvariant());
    }
}