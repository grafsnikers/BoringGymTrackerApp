using System.Net;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Выбор репозитория из списка (тикет 11-repo-picker): парсинг списка репозиториев
/// (GET user/repos) через подменённый транспорт и чистая логика выбора/fallback.
/// </summary>
public class RepoPickerTests
{
    private const string Token = "tok";

    private static (GitHubClient Client, FakeHttpHandler Handler) Create(
        params Func<HttpRequestMessage, HttpResponseMessage>[] responders)
    {
        var handler = new FakeHttpHandler(responders);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var js = new FakeJsRuntime();
        js.Storage["gymtracker.token"] = Token;
        return (new GitHubClient(http, new TokenStore(js)), handler);
    }

    // ---- GitHubClient.ListReposAsync ----

    [Fact]
    public async Task ListRepos_GetsUserReposWithParamsAndReturnsNames()
    {
        var (client, handler) = Create(_ => FakeHttpHandler.Json(
            HttpStatusCode.OK,
            """[{"name":"gym","full_name":"sv/gym"},{"name":"notes","full_name":"sv/notes"}]"""));

        var repos = await client.ListReposAsync();

        Assert.Equal(new[] { "gym", "notes" }, repos);
        Assert.Equal(
            "https://api.github.com/user/repos?per_page=100&affiliation=owner",
            handler.Requests[0].RequestUri!.ToString());
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal($"Bearer {Token}", handler.Requests[0].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task ListRepos_ExplicitToken_UsesGivenToken()
    {
        var (client, handler) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, "[]"));

        await client.ListReposAsync("fresh-pat");

        Assert.Equal("Bearer fresh-pat", handler.Requests[0].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task ListRepos_EmptyArray_ReturnsEmptyList()
    {
        var (client, _) = Create(_ => FakeHttpHandler.Json(HttpStatusCode.OK, "[]"));

        var repos = await client.ListReposAsync();

        Assert.Empty(repos);
    }

    [Fact]
    public async Task ListRepos_MissingName_IsSkipped()
    {
        var (client, _) = Create(_ => FakeHttpHandler.Json(
            HttpStatusCode.OK, """[{"name":"gym"},{"full_name":"sv/no-name"},{"name":"notes"}]"""));

        var repos = await client.ListReposAsync();

        Assert.Equal(new[] { "gym", "notes" }, repos);
    }

    [Fact]
    public async Task ListRepos_401_ThrowsGithubAuthException()
    {
        var (client, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}"""));

        await Assert.ThrowsAsync<GithubAuthException>(() => client.ListReposAsync());
    }

    [Fact]
    public async Task ListRepos_NonArrayResponse_ThrowsGithubApiException()
    {
        var (client, _) = Create(
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"message":"Not Found"}"""));

        await Assert.ThrowsAsync<GithubApiException>(() => client.ListReposAsync());
    }

    [Fact]
    public async Task ListRepos_NoToken_ThrowsNotConfigured()
    {
        var handler = new FakeHttpHandler(_ => FakeHttpHandler.Json(HttpStatusCode.OK, "[]"));
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var client = new GitHubClient(http, new TokenStore(new FakeJsRuntime()));

        await Assert.ThrowsAsync<GithubNotConfiguredException>(() => client.ListReposAsync());
        Assert.Empty(handler.Requests);
    }

    // ---- RepoPicker.DefaultSelection (fallback-логика выбора) ----

    [Fact]
    public void DefaultSelection_SavedRepoInList_SelectsSaved()
    {
        var selection = RepoPicker.DefaultSelection(new[] { "gym", "notes" }, "notes");

        Assert.Equal("notes", selection);
    }

    [Fact]
    public void DefaultSelection_SavedRepoNotInList_SelectsFirst()
    {
        var selection = RepoPicker.DefaultSelection(new[] { "gym", "notes" }, "old-repo");

        Assert.Equal("gym", selection);
    }

    [Fact]
    public void DefaultSelection_SavedRepoDiffersInCase_SelectsListEntry()
    {
        // GitHub нечувствителен к регистру имён репозиториев
        var selection = RepoPicker.DefaultSelection(new[] { "GymTracker" }, "gymtracker");

        Assert.Equal("GymTracker", selection);
    }

    [Fact]
    public void DefaultSelection_EmptyList_ReturnsNull()
    {
        Assert.Null(RepoPicker.DefaultSelection(Array.Empty<string>(), "gym"));
    }

    [Fact]
    public void EmptyListMessage_TellsUserNoReposFound()
    {
        Assert.Contains("не найдено", RepoPicker.EmptyListMessage);
    }
}
