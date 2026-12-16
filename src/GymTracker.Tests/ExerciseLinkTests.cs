using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// ExerciseLink без сети: относительный URI упражнения и экранирование имени
/// (пробелы, «&amp;», не-ASCII) — то, из-за чего имя живёт в query, а не в route.
/// </summary>
public class ExerciseLinkTests
{
    private const string Prefix = "exercises?name=";

    [Fact]
    public void ToUrl_SimpleName_RelativeUriWithoutLeadingSlash()
    {
        var url = ExerciseLink.ToUrl("присед");

        Assert.StartsWith("exercises?", url); // URI относительный, резолвится от подпути приложения
        Assert.Equal("присед", QueryValue(url));
    }

    [Fact]
    public void ToUrl_TrimsSurroundingWhitespace()
    {
        Assert.Equal(ExerciseLink.ToUrl("жим лежа"), ExerciseLink.ToUrl("  жим лежа "));
    }

    [Fact]
    public void ToUrl_EscapesSpaceAndAmpersand()
    {
        var url = ExerciseLink.ToUrl("жим & тяга");

        Assert.DoesNotContain(" ", url);
        Assert.DoesNotContain("&", url[Prefix.Length..]); // «&» внутри значения не рвёт query
        Assert.Equal("жим & тяга", QueryValue(url));
    }

    [Fact]
    public void ToUrl_RoundTripsNonAsciiName()
    {
        Assert.Equal("Жим лежа, узкий хват", QueryValue(ExerciseLink.ToUrl("Жим лежа, узкий хват")));
    }

    [Fact]
    public void ToUrl_SlashInName_DoesNotBreakRoute()
    {
        // слэш в имени не должен стать сегментом маршрута: он экранируется
        var url = ExerciseLink.ToUrl("жим/тяга");
        Assert.DoesNotContain("/", url[Prefix.Length..]);
        Assert.Equal("жим/тяга", QueryValue(url));
    }

    [Fact]
    public void ToUrl_EmptyName_FallsBackToRoute()
    {
        Assert.Equal("exercises", ExerciseLink.ToUrl("   "));
        Assert.Equal("exercises", ExerciseLink.ToUrl(string.Empty));
    }

    private static string QueryValue(string url)
    {
        Assert.StartsWith(Prefix, url);
        return Uri.UnescapeDataString(url[Prefix.Length..]);
    }
}