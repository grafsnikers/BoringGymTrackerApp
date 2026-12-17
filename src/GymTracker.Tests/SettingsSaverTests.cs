using System.Net;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// «Проверить и сохранить» на экране Настроек (тикет 10-owner-from-token,
/// тикет 17-owner-deadend-unblock): owner подставляется из login ответа
/// GET /user, а при смене токена — всегда из login нового токена.
/// Сеть подменена FakeHttpHandler, localStorage — FakeJsRuntime.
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
        var tokens = new GitHubSettingsStore(js);
        var github = new GitHubClient(http, tokens, new WorkoutCacheStore(js));
        return (new SettingsSaver(github, tokens), js, handler);
    }

    private static SettingsSaveInput Input(
        string? token = Token,
        string owner = "",
        string repo = "gym",
        string branch = "main",
        bool tokenSaved = false,
        string? savedToken = null,
        string? savedOwner = null)
    {
        // по умолчанию сохранённый owner = значение поля owner (типичный UI-кейс:
        // поле подгружает сохранённые настройки); savedToken — чтобы тест не
        // путал «пустая ветка first-save» с «токен изменился»
        if (savedOwner is null)
        {
            savedOwner = owner;
        }

        savedToken ??= token;

        return new SettingsSaveInput
        {
            TokenInput = token,
            SavedToken = savedToken,
            TokenSaved = tokenSaved,
            SavedOwner = savedOwner,
            OwnerInput = owner,
            RepoInput = repo,
            BranchInput = branch,
        };
    }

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
        // (второй ответ — проверка репозитория при сохранении, тикет 18)
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""),
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"id":1,"name":"gym"}"""),
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, "[]"));

        await saver.SaveAsync(Input());

        // новый клиент поверх того же localStorage и того же фейкового транспорта
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var githubAfterSave = new GitHubClient(http, new GitHubSettingsStore(js), new WorkoutCacheStore(js));
        await githubAfterSave.ListWorkoutsAsync();

        var contentsRequest = handler.Requests[^1];
        Assert.Equal(
            "https://api.github.com/repos/sv/gym/contents/data?ref=main",
            contentsRequest.RequestUri!.ToString());
    }

    [Fact]
    public async Task Save_FirstSave_EmptySavedOwner_ManualOwnerUsed_OverLogin()
    {
        // первое сохранение: сохранённого owner нет (поле owner пустое),
        // введённое значение приоритетно над login из GET /user (тикет 10)
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(
            Input(owner: " org-name ", savedOwner: null));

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
    public async Task Save_TokenChanged_OwnerReplacedByNewLogin()
    {
        // тикет 17: смена токена переподставляет owner из login нового токена,
        // игнорируя сохранённый owner (иначе неверный owner из старых настроек
        // был бы нечем исправить — поле owner в UI disabled)
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"new-login"}"""));

        var outcome = await saver.SaveAsync(
            Input(owner: "old-owner", tokenSaved: true, savedToken: "old-pat"));

        Assert.Equal("new-login", outcome.Owner);
        Assert.Equal("new-login", js.Storage["gymtracker.owner"]);
    }

    [Fact]
    public async Task Save_TokenChanged_EmptyLogin_KeepsSavedOwner()
    {
        // новый токен не вернул login: сохранённый owner (SavedOwner) остаётся
        // даже когда поле owner уже подставлено из appsettings.json,
        // сохранение проходит (решение владельца, тикет 17)
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"type":"User"}"""));

        var outcome = await saver.SaveAsync(
            Input(token: "new-pat", owner: "appsettings-owner", savedOwner: "old-owner",
                tokenSaved: true, savedToken: "old-pat"));

        Assert.Equal("old-owner", outcome.Owner);
        Assert.Equal("old-owner", js.Storage["gymtracker.owner"]);
        Assert.Equal("new-pat", js.Storage["gymtracker.token"]);
    }

    [Fact]
    public async Task Save_WhitespaceVariantOfToken_TreatedAsUnchanged()
    {
        // токен, отличающийся от сохранённого только пробелами, — тот же токен:
        // ветка смены токена не срабатывает, owner берётся из сохранённого
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(
            Input(token: "old-pat", owner: "old-owner", tokenSaved: true,
                savedToken: " old-pat ", savedOwner: "old-owner"));

        Assert.Equal("old-owner", outcome.Owner);
        Assert.Equal("old-owner", js.Storage["gymtracker.owner"]);
    }

    [Fact]
    public async Task Save_TokenChanged_NoOwnerAnywhere_ThrowsNotConfigured_NothingSaved()
    {
        // новый токен без login и сохранённого owner нет: ошибка сохранения,
        // в GitHubSettingsStore ничего не уходит (в т.ч. токен)
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"type":"User"}"""));

        await Assert.ThrowsAsync<GithubNotConfiguredException>(
            () => saver.SaveAsync(
                Input(owner: "", tokenSaved: true, savedToken: "old-pat")));

        Assert.False(js.Storage.ContainsKey("gymtracker.token"));
        Assert.False(js.Storage.ContainsKey("gymtracker.owner"));
    }

    [Fact]
    public async Task Save_EmptyBranch_StoresDefaultBranch()
    {
        var (saver, js, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var outcome = await saver.SaveAsync(Input(branch: ""));

        Assert.Equal(GitHubSettingsStore.DefaultBranch, outcome.Branch);
        Assert.Equal(GitHubSettingsStore.DefaultBranch, js.Storage["gymtracker.branch"]);
    }

    // ---- Проверка репозитория перед сохранением (тикет 18) ----

    [Fact]
    public async Task Save_RepositoryFound_SavesEverythingAndChecksRepoWithInputToken()
    {
        // успех проверки репо: сохранены все четыре настройки, запрос к репо
        // уходит после GET /user и с тем же токеном, что проверяли
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""),
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"id":1,"name":"gym","private":true}"""));

        var outcome = await saver.SaveAsync(Input(owner: "sv"));

        Assert.Equal("sv", outcome.Login);
        Assert.Equal("sv", outcome.Owner);
        Assert.Equal("gym", outcome.Repo);
        Assert.Equal(GitHubSettingsStore.DefaultBranch, outcome.Branch);
        Assert.Equal(Token, js.Storage["gymtracker.token"]);
        Assert.Equal("sv", js.Storage["gymtracker.owner"]);
        Assert.Equal("gym", js.Storage["gymtracker.repo"]);
        Assert.Equal(GitHubSettingsStore.DefaultBranch, js.Storage["gymtracker.branch"]);

        Assert.Equal("https://api.github.com/repos/sv/gym", handler.Requests[1].RequestUri!.ToString());
        Assert.Equal("Bearer tok", handler.Requests[1].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task Save_Repository404_ThrowsNotFound_NothingSaved()
    {
        // репозитория нет либо токену нет доступа: ошибка — и в GitHubSettingsStore
        // не уходит ни токен, ни owner/repo/branch (как при неверном токене)
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""),
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""));

        var ex = await Assert.ThrowsAsync<GithubNotFoundException>(
            () => saver.SaveAsync(Input()));

        Assert.Contains("не найден", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("токен", ex.Message, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("https://api.github.com/repos/sv/gym", handler.Requests[1].RequestUri!.ToString());

        Assert.False(js.Storage.ContainsKey("gymtracker.token"));
        Assert.False(js.Storage.ContainsKey("gymtracker.owner"));
        Assert.False(js.Storage.ContainsKey("gymtracker.repo"));
        Assert.False(js.Storage.ContainsKey("gymtracker.branch"));
    }

    [Fact]
    public async Task Save_TokenInvalid_RepositoryNotRequested()
    {
        // порядок: невалидный токен падает на GET /user — запроса репо нет
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}"""));

        await Assert.ThrowsAsync<GithubAuthException>(() => saver.SaveAsync(Input(owner: "sv")));

        Assert.Single(handler.Requests);
        Assert.Equal("https://api.github.com/user", handler.Requests[0].RequestUri!.ToString());
        Assert.False(js.Storage.ContainsKey("gymtracker.token"));
    }

    [Fact]
    public async Task Save_EmptyRepository_ThrowsNotConfigured_WithoutRepositoryRequest()
    {
        // пустой repo — та же ошибка конфигурации, что и при чтении настроек,
        // и запрос к репозиторию не отправляется
        var (saver, js, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"login":"sv"}"""));

        var ex = await Assert.ThrowsAsync<GithubNotConfiguredException>(
            () => saver.SaveAsync(Input(repo: "   ")));

        Assert.Equal(GitHubClient.RepositoryNotSetMessage, ex.Message);
        Assert.Single(handler.Requests); // только GET /user
        Assert.False(js.Storage.ContainsKey("gymtracker.token"));
        Assert.False(js.Storage.ContainsKey("gymtracker.repo"));
    }
}
