using System.Net;
using System.Text;
using System.Text.Json;
using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// GitHubClient без сети: URL, тело запросов, base64, sha и ретрай на 409 —
/// через подмену HttpMessageHandler и заглушку localStorage.
/// </summary>
public class GitHubClientTests
{
    private const string Owner = "sv";
    private const string Repo = "gym";
    private const string Token = "tok";

    private static (GitHubClient Client, FakeHttpHandler Handler, FakeJsRuntime Js) CreateClient(
        params Func<HttpRequestMessage, HttpResponseMessage>[] responders) =>
        CreateClient("main", responders);

    private static (GitHubClient Client, FakeHttpHandler Handler, FakeJsRuntime Js) CreateClient(
        string branch, params Func<HttpRequestMessage, HttpResponseMessage>[] responders)
    {
        var handler = new FakeHttpHandler(responders);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var js = new FakeJsRuntime();
        js.Storage["gymtracker.token"] = Token;
        js.Storage["gymtracker.owner"] = Owner;
        js.Storage["gymtracker.repo"] = Repo;
        js.Storage["gymtracker.branch"] = branch;
        return (new GitHubClient(http, new GitHubSettingsStore(js), new WorkoutCacheStore(js)), handler, js);
    }

    private static HttpResponseMessage JsonOk(string json) => FakeHttpHandler.Json(HttpStatusCode.OK, json);

    private static string Base64(Workout workout) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(WorkoutJson.Serialize(workout)));

    private static Workout SampleWorkout() => new()
    {
        Date = new DateTime(2026, 12, 13),
        Exercises =
        [
            new Exercise
            {
                Name = "Bench Press",
                Sets = [new WorkoutSet { Weight = 62.5m, Reps = 5 }],
            },
        ],
    };

    // ---- ValidateTokenAsync ----

    [Fact]
    public async Task ValidateToken_GetsUserWithBearerAndReturnsLogin()
    {
        var (client, handler, _) = CreateClient(_ => JsonOk("""{"login":"sv"}"""));

        var login = await client.ValidateTokenAsync();

        Assert.Equal("sv", login);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal("https://api.github.com/user", handler.Requests[0].RequestUri!.ToString());
        Assert.Equal($"Bearer {Token}", handler.Requests[0].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task ValidateToken_OverrideToken_UsesGivenToken()
    {
        var (client, handler, _) = CreateClient(_ => JsonOk("""{"login":"sv"}"""));

        await client.ValidateTokenAsync("fresh-pat");

        Assert.Equal("Bearer fresh-pat", handler.Requests[0].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task ValidateToken_401_ThrowsGithubAuthException()
    {
        var (client, _, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}"""));

        var ex = await Assert.ThrowsAsync<GithubAuthException>(() => client.ValidateTokenAsync());

        Assert.Contains("токен", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task ValidateToken_НетТокена_ThrowsNotConfigured()
    {
        var (client, handler, js) = CreateClient(_ => JsonOk("{}"));
        js.Storage.Clear();

        await Assert.ThrowsAsync<GithubNotConfiguredException>(() => client.ValidateTokenAsync());
        Assert.Empty(handler.Requests); // запрос даже не отправляется
    }

    // ---- ListWorkoutsAsync ----

    [Fact]
    public async Task ListWorkouts_FiltersJsonFilesAndSortsByDateDesc()
    {
        var workout13 = SampleWorkout(); // 2026-12-13
        var workout12 = SampleWorkout();
        workout12.Date = new DateTime(2026, 12, 12);

        var (client, handler, _) = CreateClient(
            _ => JsonOk("""
                [
                  {"name":"README.txt","path":"data/README.txt","type":"file"},
                  {"name":"2026-12-13-bench-press.json","path":"data/2026-12-13-bench-press.json","type":"file"},
                  {"name":"2026-12-12-bench-press.json","path":"data/2026-12-12-bench-press.json","type":"file"}
                ]
                """),
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // снапшота нет — fallback
            _ => JsonOk($$"""
                {"name":"f.json","path":"data/f.json","sha":"sha1","content":"{{Base64(workout13)}}"}
                """),
            _ => JsonOk($$"""
                {"name":"f.json","path":"data/f.json","sha":"sha2","content":"{{Base64(workout12)}}"}
                """));

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        // GET списка + GET снапшота (404) + 2 GET содержимого (README.txt не читается)
        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal(
            "https://api.github.com/repos/sv/gym/contents/data?ref=main",
            handler.Requests[0].RequestUri!.ToString());
        Assert.Equal(2, workouts.Count);
        Assert.Equal(new DateTime(2026, 12, 13), workouts[0].Date);
        Assert.Equal(new DateTime(2026, 12, 12), workouts[1].Date);
        Assert.Equal("Bench Press", workouts[0].Exercises[0].Name);
    }

    [Fact]
    public async Task ListWorkouts_CachesResult()
    {
        var workout = SampleWorkout();
        var (client, handler, _) = CreateClient(
            _ => JsonOk("""
                [{"name":"2026-12-13-bench-press.json","path":"data/2026-12-13-bench-press.json","type":"file"}]
                """),
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // снапшота нет
            _ => JsonOk($$"""
                {"name":"f.json","path":"data/f.json","sha":"sha1","content":"{{Base64(workout)}}"}
                """));

        await client.ListWorkoutsAsync();
        var requestsAfterFirst = handler.Requests.Count;
        await client.ListWorkoutsAsync(); // из кэша — новых запросов нет

        Assert.Equal(requestsAfterFirst, handler.Requests.Count);
    }

    // ---- Зеркало между сессиями (WorkoutCacheStore) ----

    [Fact]
    public async Task ListWorkouts_Success_WritesSessionMirror()
    {
        var workout = SampleWorkout();
        var (client, _, js) = CreateClient(
            _ => JsonOk("""
                [{"name":"2026-12-13-bench-press.json","path":"data/2026-12-13-bench-press.json","type":"file"}]
                """),
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // снапшота нет
            _ => JsonOk($$"""
                {"name":"f.json","path":"data/f.json","sha":"sha1","content":"{{Base64(workout)}}"}
                """));

        await client.ListWorkoutsAsync();

        Assert.True(js.Storage.ContainsKey("gymtracker.cache.v1"));
        var cached = await client.GetCachedWorkoutsAsync();
        Assert.NotNull(cached);
        var stored = Assert.Single(cached);
        Assert.Equal("Bench Press", stored.Workout.Exercises[0].Name);
        Assert.Equal("data/2026-12-13-bench-press.json", stored.Path);
    }

    [Fact]
    public async Task ListWorkouts_EmptyData_OverwritesMirrorWithEmpty()
    {
        var (client, _, js) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}""")); // листинга data/ нет
        // зеркало со старой тренировкой
        await new WorkoutCacheStore(js).SaveAsync(
            Owner, Repo, [new StoredWorkout(SampleWorkout(), "data/old.json")]);

        var workouts = await client.ListWorkoutsAsync();

        Assert.Empty(workouts);
        var cached = await client.GetCachedWorkoutsAsync();
        Assert.NotNull(cached); // пустая история — валидное состояние, не «кеша нет»
        Assert.Empty(cached);
    }

    [Fact]
    public async Task GetCachedWorkouts_NoSettings_ReturnsNull_NoRequests()
    {
        var (client, handler, js) = CreateClient(_ => JsonOk("[]"));
        js.Storage.Clear();

        Assert.Null(await client.GetCachedWorkoutsAsync());
        Assert.Empty(handler.Requests); // ни одного запроса: зеркало читается из localStorage
    }

    [Fact]
    public async Task GetCachedWorkouts_AfterRepoChange_ReturnsNull()
    {
        var (client, _, js) = CreateClient(_ => JsonOk("[]"));
        await new WorkoutCacheStore(js).SaveAsync(
            Owner, Repo, [new StoredWorkout(SampleWorkout(), "data/old.json")]);
        js.Storage["gymtracker.repo"] = "other"; // репозиторий сменился

        Assert.Null(await client.GetCachedWorkoutsAsync());
    }

    [Fact]
    public async Task SaveWorkout_ExistingMirror_ReplacesEntry()
    {
        var (client, _, js) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha: файла нет
            _ => JsonOk("{}")); // PUT
        await new WorkoutCacheStore(js).SaveAsync(
            Owner, Repo, [new StoredWorkout(SampleWorkout(), "data/2026-12-13-bench-press.json")]);
        var fresh = SampleWorkout();
        fresh.Exercises[0].Sets[0].Weight = 80m;

        await client.SaveWorkoutAsync(fresh, "data/2026-12-13-bench-press.json");

        var cached = await client.GetCachedWorkoutsAsync();
        Assert.NotNull(cached);
        var stored = Assert.Single(cached);
        Assert.Equal("data/2026-12-13-bench-press.json", stored.Path);
        Assert.Equal(80m, stored.Workout.Exercises[0].Sets[0].Weight); // зеркало обновилось
    }

    [Fact]
    public async Task SaveWorkout_NewFile_InsertsIntoMirrorSortedNewestFirst()
    {
        var (client, _, js) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""),
            _ => JsonOk("{}"));
        await new WorkoutCacheStore(js).SaveAsync(
            Owner, Repo, [new StoredWorkout(SampleWorkout(), "data/2026-12-13-old.json")]); // 2026-12-13
        var newer = SampleWorkout();
        newer.Date = new DateTime(2026, 12, 14);

        await client.SaveWorkoutAsync(newer, "data/2026-12-14-new.json");

        var cached = await client.GetCachedWorkoutsAsync();
        Assert.NotNull(cached);
        Assert.Equal(2, cached.Count);
        Assert.Equal("data/2026-12-14-new.json", cached[0].Path); // новые к старым
        Assert.Equal("data/2026-12-13-old.json", cached[1].Path);
    }

    [Fact]
    public async Task SaveWorkout_NoMirror_DoesNotCreateKey()
    {
        var (client, _, js) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""),
            _ => JsonOk("{}"));

        await client.SaveWorkoutAsync(SampleWorkout());

        // зеркала нет — частичное зеркало не создаём (холодный старт сделает полное чтение)
        Assert.False(js.Storage.ContainsKey("gymtracker.cache.v1"));
    }

    [Fact]
    public async Task ListWorkouts_RateLimit_ThrowsWithRemainingAndReset()
    {
        var reset = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600;
        var (client, _, _) = CreateClient(_ =>
        {
            var response = FakeHttpHandler.Json(
                HttpStatusCode.Forbidden, """{"message":"API rate limit exceeded"}""");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", reset.ToString());
            return response;
        });

        var ex = await Assert.ThrowsAsync<GithubRateLimitException>(() => client.ListWorkoutsAsync());

        Assert.Equal(0, ex.Remaining);
        Assert.NotNull(ex.ResetAt);
        Assert.Equal(reset, ex.ResetAt.Value.ToUnixTimeSeconds());
        Assert.Contains("лимит", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---- GetWorkoutAsync ----

    [Fact]
    public async Task GetWorkout_ParsesBase64Content()
    {
        var workout = SampleWorkout();
        var (client, handler, _) = CreateClient(
            _ => JsonOk($$"""
                {"name":"2026-12-13-bench-press.json","path":"data/2026-12-13-bench-press.json",
                 "sha":"sha1","content":"{{Base64(workout)}}"}
                """));

        var restored = await client.GetWorkoutAsync("data/2026-12-13-bench-press.json");

        Assert.NotNull(restored);
        Assert.Equal(workout.Date, restored.Date);
        Assert.Equal(
            "https://api.github.com/repos/sv/gym/contents/data/2026-12-13-bench-press.json?ref=main",
            handler.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task GetWorkout_404_ThrowsNotFound()
    {
        var (client, _, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""));

        await Assert.ThrowsAsync<GithubNotFoundException>(
            () => client.GetWorkoutAsync("data/missing.json"));
    }

    // ---- SaveWorkoutAsync ----

    [Fact]
    public async Task SaveWorkout_NewFile_PutsBase64MessageBranchWithoutSha()
    {
        var workout = SampleWorkout();
        var (client, handler, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha: файла нет
            _ => FakeHttpHandler.Json(HttpStatusCode.Created, """{"content":{"sha":"new-sha"}}""")); // PUT

        await client.SaveWorkoutAsync(workout);

        Assert.Equal(2, handler.Requests.Count);
        var put = handler.Requests[1];
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal(
            "https://api.github.com/repos/sv/gym/contents/data/2026-12-13-bench-press.json?ref=main",
            put.RequestUri!.ToString());

        using var payload = JsonDocument.Parse(handler.RequestBodies[1]!);
        Assert.Equal("workout: 2026-12-13", payload.RootElement.GetProperty("message").GetString());
        Assert.Equal("main", payload.RootElement.GetProperty("branch").GetString());
        Assert.Equal(Base64(workout), payload.RootElement.GetProperty("content").GetString());
        Assert.False(payload.RootElement.TryGetProperty("sha", out _)); // новый файл — sha нет
    }

    [Fact]
    public async Task SaveWorkout_ExplicitPath_PutsToThatFileNotSlug()
    {
        var workout = SampleWorkout();
        var (client, handler, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha: файла нет
            _ => FakeHttpHandler.Json(HttpStatusCode.Created, """{"content":{"sha":"new-sha"}}""")); // PUT

        // тикет 02: правка пишет в файл, из которого читали, даже когда slug
        // из имени первого упражнения уже не совпадает с путём
        await client.SaveWorkoutAsync(workout, "data/2026-12-13-renamed.json");

        var put = handler.Requests[1];
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal(
            "https://api.github.com/repos/sv/gym/contents/data/2026-12-13-renamed.json?ref=main",
            put.RequestUri!.ToString());
    }

    [Fact]
    public async Task SaveWorkout_ExistingFile_IncludesFreshSha()
    {
        var (client, handler, _) = CreateClient(
            _ => JsonOk("""{"name":"f.json","path":"data/f.json","sha":"current-sha"}"""), // GET sha
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"content":{"sha":"updated"}}""")); // PUT

        await client.SaveWorkoutAsync(SampleWorkout());

        using var payload = JsonDocument.Parse(handler.RequestBodies[1]!);
        Assert.Equal("current-sha", payload.RootElement.GetProperty("sha").GetString());
    }

    [Fact]
    public async Task SaveWorkout_FaylEsNaVetkeNeDefault_ShaChitaetsyaSSRefVetkiNe422()
    {
        // Сценарий с телефона: файл уже лежит на ветке vova (предыдущий автосейв),
        // на main (default) его нет. GET sha без ?ref=vova читает main → 404 →
        // PUT без sha → 422 «invalid request "sha" wasn't supplied».
        var (client, handler, _) = CreateClient("vova", request =>
        {
            if (request.Method == HttpMethod.Put)
            {
                var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                using var payload = JsonDocument.Parse(body);
                return payload.RootElement.TryGetProperty("sha", out _)
                    ? FakeHttpHandler.Json(HttpStatusCode.OK, """{"content":{"sha":"updated"}}""")
                    : FakeHttpHandler.Json(
                        HttpStatusCode.UnprocessableEntity,
                        """{"message":"invalid request \"sha\" wasn't supplied"}""");
            }

            // файл есть только на ветке vova: GET с ?ref=vova отдаёт sha, без ref (main) — 404
            return request.RequestUri!.Query.Contains("ref=vova", StringComparison.Ordinal)
                ? JsonOk("""{"name":"f.json","path":"data/f.json","sha":"sha-on-vova"}""")
                : FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}""");
        });

        await client.SaveWorkoutAsync(SampleWorkout()); // не должно падать в 422

        // sha прочитан именно с настроенной ветки
        var getSha = handler.Requests[0];
        Assert.Equal(HttpMethod.Get, getSha.Method);
        Assert.Contains("ref=vova", getSha.RequestUri!.Query, StringComparison.Ordinal);

        using var putPayload = JsonDocument.Parse(handler.RequestBodies[1]!);
        Assert.Equal("sha-on-vova", putPayload.RootElement.GetProperty("sha").GetString());
        Assert.Equal("vova", putPayload.RootElement.GetProperty("branch").GetString());
    }

    [Fact]
    public async Task SaveWorkout_Conflict_RetriesOnceWithFreshSha()
    {
        var workout = SampleWorkout();
        var (client, handler, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha
            _ => FakeHttpHandler.Json(HttpStatusCode.Conflict, """{"message":"sha mismatch"}"""), // PUT → 409
            _ => JsonOk("""{"name":"f.json","path":"data/f.json","sha":"fresh-sha"}"""), // повторный GET sha
            _ => FakeHttpHandler.Json(HttpStatusCode.OK, """{"content":{"sha":"updated"}}""")); // повторный PUT → ок

        await client.SaveWorkoutAsync(workout);

        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[2].Method); // перечитали sha
        Assert.Equal(HttpMethod.Put, handler.Requests[3].Method);

        using var payload = JsonDocument.Parse(handler.RequestBodies[3]!);
        Assert.Equal("fresh-sha", payload.RootElement.GetProperty("sha").GetString());
        // тело не изменилось — те же message/content/branch
        using var firstPayload = JsonDocument.Parse(handler.RequestBodies[1]!);
        Assert.Equal(
            firstPayload.RootElement.GetProperty("content").GetString(),
            payload.RootElement.GetProperty("content").GetString());
    }

    [Fact]
    public async Task SaveWorkout_ConflictPersists_ThrowsConflictAfterRetry()
    {
        var (client, handler, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha
            _ => FakeHttpHandler.Json(HttpStatusCode.Conflict, """{"message":"sha mismatch"}"""), // PUT → 409
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha
            _ => FakeHttpHandler.Json(HttpStatusCode.Conflict, """{"message":"sha mismatch"}""")); // PUT → 409

        await Assert.ThrowsAsync<GithubConflictException>(() => client.SaveWorkoutAsync(SampleWorkout()));

        Assert.Equal(4, handler.Requests.Count); // ровно один повтор
    }

    [Fact]
    public async Task SaveWorkout_InvalidatesListCache()
    {
        var workout = SampleWorkout();
        var (client, handler, _) = CreateClient(
            _ => JsonOk("""
                [{"name":"2026-12-13-bench-press.json","path":"data/2026-12-13-bench-press.json","type":"file"}]
                """),
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // снапшота нет
            _ => JsonOk($$"""
                {"name":"f.json","path":"data/f.json","sha":"sha1","content":"{{Base64(workout)}}"}
                """),
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha тренировки
            _ => FakeHttpHandler.Json(HttpStatusCode.Created, """{"content":{"sha":"new-sha"}}""")); // PUT

        await client.ListWorkoutsAsync(); // 3 запроса (листинг + снапшот 404 + файл)
        var afterList = handler.Requests.Count;
        await client.SaveWorkoutAsync(workout); // +2 (GET sha 404 + PUT)
        await client.ListWorkoutsAsync(); // кэш инвалидирован — список читается заново

        Assert.Equal(afterList + 5, handler.Requests.Count); // +2 сохранение, +3 повторное чтение списка
    }

    [Fact]
    public async Task ListWorkouts_DataDirectory404_ReturnsEmptyList()
    {
        // репозиторий только что создан — каталога data/ еще нет: это не ошибка
        var (client, handler, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""));

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Empty(workouts);
        Assert.Single(handler.Requests); // ошибка не бросается, повторных запросов нет
    }

    [Fact]
    public async Task ListWorkouts_403БезПрав_ThrowsFriendlyForbidden()
    {
        var (client, _, _) = CreateClient(_ => FakeHttpHandler.Json(
            HttpStatusCode.Forbidden, """{"message":"Resource not accessed by integration"}"""));

        var ex = await Assert.ThrowsAsync<GithubApiException>(() => client.ListWorkoutsAsync());

        Assert.Equal(403, ex.StatusCode);
        Assert.Contains("прав", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ListWorkouts_403RateLimit_ThrowsRateLimit()
    {
        var (client, _, _) = CreateClient(_ =>
        {
            var response = FakeHttpHandler.Json(
                HttpStatusCode.Forbidden, """{"message":"API rate limit exceeded"}""");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            return response;
        });

        await Assert.ThrowsAsync<GithubRateLimitException>(() => client.ListWorkoutsAsync());
    }

    [Fact]
    public async Task GetWorkout_404SRateLimitHeaders_ThrowsNotFoundNotRateLimit()
    {
        // GitHub присылает X-RateLimit-* у ВСЕХ ответов, поэтому «файла нет»
        // (404 с остатком 4999) — не «превышен лимит запросов»
        var (client, _, _) = CreateClient(_ =>
        {
            var response = FakeHttpHandler.Json(
                HttpStatusCode.NotFound, """{"message":"Not Found"}""");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Limit", "5000");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "4999");
            return response;
        });

        var ex = await Assert.ThrowsAsync<GithubNotFoundException>(
            () => client.GetWorkoutAsync("data/2026-12-13-bench-press.json"));

        Assert.Equal(404, ex.StatusCode);
    }

    [Fact]
    public async Task SaveWorkout_404SRateLimitHeaders_ThrowsNotFoundNotRateLimit()
    {
        // PUT в несуществующую ветку / репозиторий без прав: 404 — это «не найдено»,
        // а не лимит (именно этот путь показывал «превышен лимит» при любой ошибке)
        var (client, _, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha
            _ =>
            {
                var response = FakeHttpHandler.Json(
                    HttpStatusCode.NotFound, """{"message":"Branch does not exist"}""");
                response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "4999");
                return response;
            }); // PUT → 404

        var ex = await Assert.ThrowsAsync<GithubNotFoundException>(
            () => client.SaveWorkoutAsync(SampleWorkout()));

        Assert.Equal(404, ex.StatusCode);
    }

    [Fact]
    public async Task GetWorkout_404WithRemainingZero_ThrowsRateLimit()
    {
        // настоящий лимит на том же пути не потерян: 404 + Remaining=0 — это лимит
        var (client, _, _) = CreateClient(_ =>
        {
            var response = FakeHttpHandler.Json(
                HttpStatusCode.NotFound, """{"message":"Not Found"}""");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            return response;
        });

        await Assert.ThrowsAsync<GithubRateLimitException>(
            () => client.GetWorkoutAsync("data/2026-12-13-bench-press.json"));
    }

    [Fact]
    public async Task SaveWorkout_SecondaryRateLimit_ThrowsThrottledNotRateLimit()
    {
        // secondary limit проходит через минуты: свой текст, не «5000 запросов в час»
        var (client, _, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""), // GET sha
            _ =>
            {
                var response = FakeHttpHandler.Json(
                    HttpStatusCode.Forbidden,
                    """{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again."}""");
                response.Headers.TryAddWithoutValidation("Retry-After", "60");
                return response;
            });

        var ex = await Assert.ThrowsAsync<GithubThrottledException>(
            () => client.SaveWorkoutAsync(SampleWorkout()));

        Assert.Contains("частоту запросов", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(ex.RetryAt);
    }

    [Fact]
    public async Task ListWorkouts_429_ThrowsThrottled()
    {
        var (client, _, _) = CreateClient(_ => FakeHttpHandler.Json(
            (HttpStatusCode)429, """{"message":"You have exceeded a secondary rate limit."}"""));

        var ex = await Assert.ThrowsAsync<GithubThrottledException>(() => client.ListWorkoutsAsync());

        Assert.Equal(429, ex.StatusCode);
    }

    [Fact]
    public async Task SaveWorkout_НекорректныйRepo_ThrowsNotConfiguredWithoutRequest()
    {
        var (client, handler, js) = CreateClient(_ => JsonOk("[]"));
        js.Storage["gymtracker.repo"] = "bad repo";

        await Assert.ThrowsAsync<GithubNotConfiguredException>(() => client.ListWorkoutsAsync());
        Assert.Empty(handler.Requests);
    }

    // ---- CheckRepositoryAsync (тикет 18) ----

    [Fact]
    public async Task CheckRepository_200_GetsRepoUrlWithBearerToken()
    {
        var (client, handler, _) = CreateClient(_ => JsonOk("""{"id":1,"name":"gym","private":true}"""));

        await client.CheckRepositoryAsync(Owner, Repo, "fresh-pat");

        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal("https://api.github.com/repos/sv/gym", handler.Requests[0].RequestUri!.ToString());
        Assert.Equal("Bearer fresh-pat", handler.Requests[0].Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task CheckRepository_404_ThrowsNotFoundNamingBothCauses()
    {
        // GitHub не различает «репозитория нет» и «токену нет доступа»:
        // сообщение называет обе причины, а не общий «Не найдено на GitHub»
        var (client, handler, _) = CreateClient(
            _ => FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}"""));

        var ex = await Assert.ThrowsAsync<GithubNotFoundException>(
            () => client.CheckRepositoryAsync(Owner, "gym-typo", Token));

        Assert.Equal(404, ex.StatusCode);
        Assert.Equal("Репозиторий не найден или нет доступа к нему с этим токеном. " +
                       "Проверьте название репозитория и права токена.", ex.Message);
        Assert.Single(handler.Requests); // повторных запросов нет
    }

    [Fact]
    public async Task CheckRepository_404RateLimit_ThrowsRateLimitNotNotFound()
    {
        // Remaining=0: это лимит, а не «репозиторий не найден»
        var (client, _, _) = CreateClient(_ =>
        {
            var response = FakeHttpHandler.Json(
                HttpStatusCode.NotFound, """{"message":"Not Found"}""");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Reset",
                (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString());
            return response;
        });

        var ex = await Assert.ThrowsAsync<GithubRateLimitException>(
            () => client.CheckRepositoryAsync(Owner, Repo, Token));

        Assert.Equal(0, ex.Remaining);
    }

    [Fact]
    public async Task CheckRepository_404СЗаголовкамиЛимита_НеRateLimit()
    {
        // заголовки лимита GitHub присылает у всех ответов: 404 с остатком
        // запросов — это «репозитория нет», а не превышение лимита
        var (client, _, _) = CreateClient(_ =>
        {
            var response = FakeHttpHandler.Json(
                HttpStatusCode.NotFound, """{"message":"Not Found"}""");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "4999");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Limit", "5000");
            return response;
        });

        await Assert.ThrowsAsync<GithubNotFoundException>(
            () => client.CheckRepositoryAsync(Owner, Repo, Token));
    }

    [Fact]
    public async Task CheckRepository_ПустойИлиНекорректныйRepo_ThrowsNotConfiguredWithoutRequest()
    {
        var (client, handler, _) = CreateClient(_ => JsonOk("{}"));

        await Assert.ThrowsAsync<GithubNotConfiguredException>(
            () => client.CheckRepositoryAsync(Owner, "", Token));
        await Assert.ThrowsAsync<GithubNotConfiguredException>(
            () => client.CheckRepositoryAsync("", Repo, Token));
        await Assert.ThrowsAsync<GithubNotConfiguredException>(
            () => client.CheckRepositoryAsync(Owner, "bad repo", Token));

        Assert.Empty(handler.Requests); // ни один запрос не отправлен
    }

    // ---- Сетевые ошибки ----

    [Fact]
    public async Task NetworkFailure_WrapsInGithubNetworkException()
    {
        using var http = new HttpClient(new ThrowingHandler())
        {
            BaseAddress = new Uri("https://api.github.com/"),
        };
        var js = new FakeJsRuntime();
        js.Storage["gymtracker.token"] = Token;
        js.Storage["gymtracker.owner"] = Owner;
        js.Storage["gymtracker.repo"] = Repo;
        var client = new GitHubClient(http, new GitHubSettingsStore(js), new WorkoutCacheStore(js));

        await Assert.ThrowsAsync<GithubNetworkException>(() => client.ValidateTokenAsync());
    }

    [Fact]
    public async Task НетРепозитория_ThrowsNotConfigured()
    {
        var (client, handler, js) = CreateClient(_ => JsonOk("[]"));
        js.Storage.Remove("gymtracker.repo");

        await Assert.ThrowsAsync<GithubNotConfiguredException>(() => client.ListWorkoutsAsync());
        Assert.Empty(handler.Requests);
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("offline");
    }
}