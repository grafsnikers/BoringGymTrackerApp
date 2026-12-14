using System.Net;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// «Проверить и сохранить» на экране Настроек (тикет 10-owner-from-token):
/// owner берётся из введённого значения, а при пустом поле — из login ответа
/// GET /user. Сеть подменена FakeHttpHandler, localStorage — FakeJsRuntime.
/// </summary>
public class SettingsSaverTests
{
    private const string Token = "tok";

    private static (SettingsSaver Saver, FakeJsRuntime Js, FakeHttpHandler Handler) Create(
        params Func<HttpRequestMessage, HttpResponseMessage>[] responders)
    {
        var handler = new FakeHttpHandler(responders);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var js = new FakeJsRuntime();
        var tokens = new TokenStore(js);
        var github = new GitHubClient(http, tokens);
        return (new SettingsSaver(github, tokens), js, handler);
    }

    private static SettingsSaveInput Input(
        string? token = Token,
        string owner = "",
        string repo = "gym",
        string branch = "main",
        bool tokenSaved = false,
        string? savedToken = null) =>
        new(token, savedToken, tokenSaved, owner, repo, branch);

    [Fact]
    public async Task Save_EmptyOwner_StoresLoginFromToken()
    {
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(Input());

        Assert.Equal("sv", outcome.Owner);
        Assert.Equal("sv", js.Storage["gymtracker.owner"]);
        Assert.Equal("https://api.github.com/user", handler.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task Save_EmptyOwnerAndEmptyLogin_ThrowsNotConfigured()
    {
        // GET /user без поля login: определить owner нечем — ошибка,
        // а не тихое сохранение пустого owner (иначе запросы упадут позже)
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"type":"User"}"""));

        await Assert.ThrowsAsync<GithubNotConfiguredException>(
            () => saver.SaveAsync(Input()));
        Assert.False(js.Storage.ContainsKey("gymtracker.owner")); // ничего не сохранено
    }

    [Fact]
    public async Task Save_EmptyOwner_ThenListWorkouts_RequestsUseLoginOwner()
    {
        // после сохранения с пустым owner запросы на других экранах уходят
        // в repos/<login>/...: новый клиент читает тот же localStorage
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""),
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, "[]"));

        await saver.SaveAsync(Input());

        // новый клиент поверх того же localStorage и того же фейкового транспорта
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var githubAfterSave = new GitHubClient(http, new TokenStore(js));
        await githubAfterSave.ListWorkoutsAsync();

        var contentsRequest = handler.Requests[^1];
        Assert.Equal(
            "https://api.github.com/repos/sv/gym/contents/data?ref=main",
            contentsRequest.RequestUri!.ToString());
    }

    [Fact]
    public async Task Save_ManualOwner_KeptNotOverriddenByLogin()
    {
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(Input(owner: " org-name "));

        Assert.Equal("org-name", outcome.Owner);
        Assert.Equal("org-name", js.Storage["gymtracker.owner"]);
    }

    [Fact]
    public async Task Save_WhitespaceOwner_TreatedAsEmpty_UsesLogin()
    {
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(Input(owner: "   "));

        Assert.Equal("sv", outcome.Owner);
        Assert.Equal("sv", js.Storage["gymtracker.owner"]);
    }

    [Fact]
    public async Task Save_NoTokenAndNothingSaved_ThrowsNotConfigured()
    {
        var (saver, _, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        await Assert.ThrowsAsync<GithubNotConfiguredException>(
            () => saver.SaveAsync(Input(token: "", tokenSaved: false)));
        Assert.Empty(handler.Requests); // до GET /user дело не дошло
    }

    [Fact]
    public async Task Save_EmptyTokenField_ReusesSavedToken_OwnerFromLogin()
    {
        // повторное сохранение: поле токена пустое, токен уже сохранён
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(
            Input(token: "", tokenSaved: true, savedToken: "saved-pat"));

        Assert.Equal("saved-pat", js.Storage["gymtracker.token"]);
        Assert.Equal("sv", outcome.Owner);
        Assert.Equal("Bearer saved-pat", handler.Requests[0].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task Save_EmptyBranch_StoresDefaultBranch()
    {
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(Input(branch: ""));

        Assert.Equal(TokenStore.DefaultBranch, outcome.Branch);
        Assert.Equal(TokenStore.DefaultBranch, js.Storage["gymtracker.branch"]);
    }
}
