using System.Net;
using GymTracker.Services;
using Xunit;
using RepoMode = GymTracker.Services.RepoPicker.RepoMode;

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
        return (new GitHubClient(http, new GitHubSettingsStore(js), new WorkoutCacheStore(js)), handler);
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
        // visibility=private: fine-grained токенам GitHub всегда даёт read-доступ ко всем
        // публичным репо (by design), поэтому в списке показываем только приватные
        Assert.Equal(
            "https://api.github.com/user/repos?per_page=100&affiliation=owner&visibility=private",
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
        var client = new GitHubClient(http, new GitHubSettingsStore(new FakeJsRuntime()), new WorkoutCacheStore(new FakeJsRuntime()));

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

    [Fact]
    public void EmptyListMessage_MentionsPrivateRepos()
    {
        // список фильтруется по visibility=private — сообщение должно это отражать
        Assert.Contains("приватн", RepoPicker.EmptyListMessage);
    }

    // ---- RepoPicker.ApplyLoad (fallback-логика экрана при загрузке списка) ----

    [Fact]
    public void ApplyLoad_Error_ManualModeWithMessageCurrentKept()
    {
        // токен невалиден / нет сети: список не загружен — ручной ввод, сохранение не блокируется
        var outcome = RepoPicker.ApplyLoad(
            Array.Empty<string>(), "GitHub отклонил токен.", "gym", keepCurrent: false);

        Assert.Equal(RepoMode.Manual, outcome.Mode);
        Assert.Equal("GitHub отклонил токен.", outcome.Message);
        Assert.Equal("gym", outcome.CurrentRepo); // введённое значение не потеряно
        Assert.Empty(outcome.Repos);
    }

    [Fact]
    public void ApplyLoad_EmptyList_ManualModeWithEmptyListMessage()
    {
        var outcome = RepoPicker.ApplyLoad(Array.Empty<string>(), null, "gym", keepCurrent: false);

        Assert.Equal(RepoMode.Manual, outcome.Mode);
        Assert.Equal(RepoPicker.EmptyListMessage, outcome.Message);
        Assert.Equal("gym", outcome.CurrentRepo);
    }

    [Fact]
    public void ApplyLoad_KeepCurrent_RepoInList_ListModeSelectionKept()
    {
        // после сохранения: текущий выбор есть в списке — остаётся list-режим
        var outcome = RepoPicker.ApplyLoad(new[] { "gym", "notes" }, null, "notes", keepCurrent: true);

        Assert.Equal(RepoMode.List, outcome.Mode);
        Assert.Equal("notes", outcome.CurrentRepo);
        Assert.Null(outcome.Message);
    }

    [Fact]
    public void ApplyLoad_KeepCurrent_RepoNotInList_ManualModeValueNotOverwritten()
    {
        // после сохранения репо введено вручную и в списке отсутствует —
        // manual-режим, значение НЕ перетирается первым из списка
        var outcome = RepoPicker.ApplyLoad(new[] { "gym", "notes" }, null, "custom-repo", keepCurrent: true);

        Assert.Equal(RepoMode.Manual, outcome.Mode);
        Assert.Equal("custom-repo", outcome.CurrentRepo);
        Assert.Null(outcome.Message);
    }

    [Fact]
    public void ApplyLoad_FreshLoad_SelectsDefaultSelection()
    {
        var outcome = RepoPicker.ApplyLoad(new[] { "gym", "notes" }, null, "old-repo", keepCurrent: false);

        Assert.Equal(RepoMode.List, outcome.Mode);
        Assert.Equal("gym", outcome.CurrentRepo);
        Assert.Null(outcome.Message);
    }

    [Fact]
    public void ApplyLoad_FreshLoad_EmptyCurrent_SelectsFirst()
    {
        var outcome = RepoPicker.ApplyLoad(new[] { "gym", "notes" }, null, "", keepCurrent: false);

        Assert.Equal(RepoMode.List, outcome.Mode);
        Assert.Equal("gym", outcome.CurrentRepo);
    }

    [Fact]
    public void ApplyLoad_KeepCurrent_EmptyCurrent_SelectsFirst()
    {
        // keepCurrent защищает только непустой текущий выбор:
        // автозагрузка при открытии без сохранённого репо выбирает первый
        var outcome = RepoPicker.ApplyLoad(new[] { "gym", "notes" }, null, "  ", keepCurrent: true);

        Assert.Equal(RepoMode.List, outcome.Mode);
        Assert.Equal("gym", outcome.CurrentRepo);
    }
}
