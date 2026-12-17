using System.Net;
using System.Text;
using System.Text.Json;
using GymTracker.Models;
using GymTracker.Services;
using Xunit;

namespace GymTracker.Tests;

/// <summary>
/// Снапшот истории в GitHubClient: sha-сверка манифеста с листингом data/,
/// fallback при отсутствии/битости снапшота, порог и фоновая best-effort
/// пересборка (PUT data/snapshots/latest.json). Ответы роутятся по URI
/// запроса; ожидание пересборки — через internal-шов LastRebuildTask.
/// </summary>
public class GitHubClientSnapshotTests
{
    private const string Owner = "sv";
    private const string Repo = "gym";
    private const string Token = "tok";

    private const string DirectoryUrl = "https://api.github.com/repos/sv/gym/contents/data?ref=main";
    private const string SnapshotUrl =
        "https://api.github.com/repos/sv/gym/contents/data/snapshots/latest.json?ref=main";

    private static (GitHubClient Client, FakeHttpHandler Handler, FakeJsRuntime Js) CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> route)
    {
        var handler = new FakeHttpHandler(route);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") };
        var js = new FakeJsRuntime();
        js.Storage["gymtracker.token"] = Token;
        js.Storage["gymtracker.owner"] = Owner;
        js.Storage["gymtracker.repo"] = Repo;
        js.Storage["gymtracker.branch"] = "main";
        return (new GitHubClient(http, new GitHubSettingsStore(js), new WorkoutCacheStore(js)), handler, js);
    }

    private static HttpResponseMessage JsonOk(string json) => FakeHttpHandler.Json(HttpStatusCode.OK, json);

    private static HttpResponseMessage NotFound() =>
        FakeHttpHandler.Json(HttpStatusCode.NotFound, """{"message":"Not Found"}""");

    private static HttpResponseMessage Created() =>
        FakeHttpHandler.Json(HttpStatusCode.Created, """{"content":{"sha":"new-sha"}}""");

    private static string Base64(Workout workout) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(WorkoutJson.Serialize(workout)));

    private static Workout Sample(int day) => new()
    {
        Date = new DateTime(2026, 12, day),
        Exercises =
        [
            new Exercise { Name = $"Ex {day}", Sets = [new WorkoutSet { Weight = 60m, Reps = 5 }] },
        ],
    };

    private static string DirectoryListing(params (string Name, string Sha)[] files) =>
        "[" + string.Join(",", files.Select(f =>
            $$"""{"name":"{{f.Name}}","path":"data/{{f.Name}}","type":"file","sha":"{{f.Sha}}"}""")) + "]";

    private static HttpResponseMessage FileContent(Workout workout) =>
        JsonOk($$"""{"name":"f.json","path":"data/f.json","sha":"x","content":"{{Base64(workout)}}"}""");

    private static string SnapshotContentBase64(WorkoutSnapshot snapshot) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(WorkoutSnapshotJson.Serialize(snapshot)));

    private static HttpResponseMessage SnapshotResponse(WorkoutSnapshot snapshot, string sha = "snap-sha") =>
        JsonOk($$"""
            {"name":"latest.json","path":"data/snapshots/latest.json","sha":"{{sha}}",
             "content":"{{SnapshotContentBase64(snapshot)}}"}
            """);

    private static WorkoutSnapshot SnapshotOf(params (string Name, string Sha, Workout Workout)[] entries) =>
        WorkoutSnapshotStore.BuildSnapshot(
            entries
                .Select(e => new WorkoutSnapshotStore.SnapshotEntry($"data/{e.Name}", e.Sha, e.Workout))
                .ToList());

    private static WorkoutSnapshot? DecodeSnapshotPayload(string jsonBody)
    {
        using var payload = JsonDocument.Parse(jsonBody);
        var content = payload.RootElement.GetProperty("content").GetString()!;
        return WorkoutSnapshotJson.Deserialize(Encoding.UTF8.GetString(Convert.FromBase64String(content)));
    }

    // ---- Чтение через снапшот ----

    [Fact]
    public async Task ListWorkouts_KeepsFilePathForSave()
    {
        var w1 = Sample(1);
        var (client, _, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(("2026-12-01-a.json", "s1")));
            }

            Assert.Equal(SnapshotUrl, uri);
            return SnapshotResponse(SnapshotOf(("2026-12-01-a.json", "s1", w1)));
        });

        var stored = await client.ListWorkoutsAsync();

        // контракт тикета 02: путь файла — часть результата ListWorkoutsAsync
        var one = Assert.Single(stored);
        Assert.Equal("data/2026-12-01-a.json", one.Path);
        Assert.Equal(1, one.Workout.Date.Day);
    }

    [Fact]
    public async Task ListWorkouts_SnapshotHit_NoPerFileGets()
    {
        var w1 = Sample(1);
        var w2 = Sample(2);
        var w3 = Sample(3);
        var snapshot = SnapshotOf(
            ("2026-12-03-c.json", "s3", w3),
            ("2026-12-01-a.json", "s1", w1),
            ("2026-12-02-b.json", "s2", w2));

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(
                    ("2026-12-01-a.json", "s1"),
                    ("2026-12-02-b.json", "s2"),
                    ("2026-12-03-c.json", "s3")));
            }

            Assert.Equal(SnapshotUrl, uri);
            return SnapshotResponse(snapshot);
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        // листинг + снапшот — ни одного пофайлового GET (было N+1)
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(3, workouts.Count);
        Assert.Equal(new DateTime(2026, 12, 3), workouts[0].Date);
        Assert.Equal(new DateTime(2026, 12, 2), workouts[1].Date);
        Assert.Equal(new DateTime(2026, 12, 1), workouts[2].Date);
        Assert.Null(client.LastRebuildTask); // 3 файла < порога — пересборка не нужна
    }

    [Fact]
    public async Task ListWorkouts_PartialShaMismatch_OnlyChangedFileFetched()
    {
        var w1 = Sample(1);
        var w2Stale = Sample(2);
        var w2Fresh = Sample(2);
        w2Fresh.Exercises[0].Sets.Add(new WorkoutSet { Weight = 70m, Reps = 3 });
        var snapshot = SnapshotOf(
            ("2026-12-01-a.json", "s1", w1),
            ("2026-12-02-b.json", "s2-old", w2Stale));

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(
                    ("2026-12-01-a.json", "s1"),
                    ("2026-12-02-b.json", "s2-new")));
            }

            if (uri == SnapshotUrl)
            {
                return SnapshotResponse(snapshot);
            }

            Assert.Contains("2026-12-02-b.json", uri); // GET только расходящегося файла
            return FileContent(w2Fresh);
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Equal(3, handler.Requests.Count); // листинг + снапшот + 1 файл
        var fresh = workouts.Single(w => w.Date == new DateTime(2026, 12, 2));
        Assert.Equal(2, fresh.Exercises[0].Sets.Count); // свежие данные, не из снапшота
    }

    [Fact]
    public async Task ListWorkouts_ManifestFileMissingFromListing_Skipped()
    {
        var snapshot = SnapshotOf(
            ("2026-12-01-a.json", "s1", Sample(1)),
            ("2026-12-02-b.json", "s2", Sample(2))); // этот файл удалён из репозитория

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(("2026-12-01-a.json", "s1")));
            }

            Assert.Equal(SnapshotUrl, uri);
            return SnapshotResponse(snapshot);
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Equal(2, handler.Requests.Count); // удалённый файл ни к чему не ведёт
        Assert.Single(workouts);
    }

    [Fact]
    public async Task ListWorkouts_CorruptFile_SkippedWithWarning_OthersReturned()
    {
        // битый JSON в data/ не роняет чтение целиком (находка ревью 2026-12-16):
        // путь пропускается с предупреждением, остальные тренировки читаются
        var w2 = Sample(2);
        var broken = Convert.ToBase64String(Encoding.UTF8.GetBytes("{не json"));

        var (client, _, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(
                    ("2026-12-01-a.json", "s1"),
                    ("2026-12-02-b.json", "s2")));
            }

            if (uri == SnapshotUrl)
            {
                return NotFound(); // fallback: пофайловые GET
            }

            return uri.Contains("2026-12-01-a.json") // ?ref=main в хвосте — EndsWith не подошёл бы
                ? JsonOk($$"""{"name":"a.json","path":"data/a.json","sha":"s1","content":"{{broken}}"}""")
                : FileContent(w2);
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Single(workouts);
        Assert.Equal(w2.Date, workouts[0].Date);
        Assert.NotNull(client.ListWarning);
        Assert.Contains("data/", client.ListWarning);
    }

    [Fact]
    public async Task ListWorkouts_ServerErrorFile_ThrowsNotSkipped()
    {
        // суженный catch (верификация 2026-12-16): 5xx — не «битый файл»,
        // ошибка проходит наверх, как до батча (прежние страницы показывали красную карточку)
        var (client, _, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(("2026-12-01-a.json", "s1")));
            }

            if (uri == SnapshotUrl)
            {
                return NotFound();
            }

            return FakeHttpHandler.Json(HttpStatusCode.ServiceUnavailable, """{"message":"boom"}""");
        });

        await Assert.ThrowsAnyAsync<GithubApiException>(() => client.ListWorkoutsAsync());
        Assert.Null(client.ListWarning);
    }

    [Fact]
    public async Task ListWorkouts_AllFilesReadable_NoWarning()
    {
        var (client, _, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(("2026-12-01-a.json", "s1")));
            }

            if (uri == SnapshotUrl)
            {
                return NotFound();
            }

            return FileContent(Sample(1));
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Single(workouts);
        Assert.Null(client.ListWarning);
    }

    [Fact]
    public async Task ListWorkouts_Snapshot404_FallsBackToPerFileGets()
    {
        var w1 = Sample(1);
        var w2 = Sample(2);

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(
                    ("2026-12-01-a.json", "s1"),
                    ("2026-12-02-b.json", "s2")));
            }

            if (uri == SnapshotUrl)
            {
                return NotFound();
            }

            return uri.EndsWith("2026-12-01-a.json") ? FileContent(w1) : FileContent(w2);
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Equal(4, handler.Requests.Count); // листинг + снапшот(404) + 2 файла — прежнее поведение
        Assert.Equal(2, workouts.Count);
        Assert.Null(client.LastRebuildTask); // 2 файла < порога
    }

    [Fact]
    public async Task ListWorkouts_CorruptSnapshot_FallsBackWithoutError()
    {
        var w1 = Sample(1);

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(("2026-12-01-a.json", "s1")));
            }

            if (uri == SnapshotUrl)
            {
                // 200, но content не base64 — снапшот битый
                return JsonOk("""{"name":"latest.json","content":"not-base64!!!"}""");
            }

            return FileContent(w1);
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Equal(3, handler.Requests.Count); // листинг + снапшот + файл
        Assert.Single(workouts);
    }

    [Fact]
    public async Task ListWorkouts_SnapshotRateLimited_ThrowsRateLimit()
    {
        var (client, _, _) = CreateClient(req =>
        {
            if (req.RequestUri!.ToString() == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(("2026-12-01-a.json", "s1")));
            }

            var response = FakeHttpHandler.Json(
                HttpStatusCode.Forbidden, """{"message":"API rate limit exceeded"}""");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            return response;
        });

        await Assert.ThrowsAsync<GithubRateLimitException>(() => client.ListWorkoutsAsync());
    }

    [Fact]
    public async Task ListWorkouts_Snapshot200WithRemainingZero_NeRateLimit()
    {
        // Remaining=0 на успешном 200 — это «последний разрешённый запрос в окне»,
        // а не ошибка чтения: снапшот битый → fallback на пофайловый путь,
        // ложного «превышен лимит запросов» на экране истории нет
        var (client, _, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(("2026-12-13-bench-press.json", "s1")));
            }

            if (uri == SnapshotUrl)
            {
                var response = JsonOk("""{"name":"latest.json","content":"not-base64!!!"}""");
                response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
                return response;
            }

            return FileContent(Sample(13));
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();

        Assert.Single(workouts);
    }

    [Fact]
    public async Task ListWorkouts_EditedFile_StaleSnapshotSha_RefetchedAfterEdit()
    {
        var old = Bench(1);
        var updated = Bench(2);
        var edited = false;
        var workoutPath =
            "https://api.github.com/repos/sv/gym/contents/data/2026-12-13-bench-press.json?ref=main";
        var snapshot = SnapshotOf(("2026-12-13-bench-press.json", "old-sha", old));

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                // после PUT тренировки blob-sha файла изменился
                return JsonOk(DirectoryListing(
                    ("2026-12-13-bench-press.json", edited ? "new-sha" : "old-sha")));
            }

            if (uri == workoutPath)
            {
                if (req.Method == HttpMethod.Get)
                {
                    // до правки этот GET не используется (sha совпал — файл не читается);
                    // GET sha внутри SaveWorkoutAsync — до edited; чтение файла после — уже нет
                    return edited
                        ? FileContent(updated) // расходящийся sha — файл читается заново
                        : JsonOk("""{"name":"f.json","sha":"old-sha"}""");
                }

                edited = true;
                return Created();
            }

            Assert.Equal(SnapshotUrl, uri);
            return SnapshotResponse(snapshot);
        });

        var first = await client.ListWorkoutsAsync(); // sha совпал — всё из снапшота
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(first.Single().Workout.Exercises[0].Sets);

        await client.SaveWorkoutAsync(updated); // файл изменён, кэш invalidated

        var second = await client.ListWorkoutsAsync();
        var stored = second.Single();
        Assert.Equal(2, stored.Workout.Exercises[0].Sets.Count); // свежие данные, не устаревший снапшот
        Assert.True(edited);
    }

    // ---- Фоновая пересборка ----

    [Fact]
    public async Task Rebuild_NoSnapshot_EnoughFiles_PutsSnapshot()
    {
        var files = Enumerable.Range(1, 21)
            .Select(i => ($"2026-11-{i:02}-ex.json", $"s{i}"))
            .ToArray();

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(files));
            }

            if (uri == SnapshotUrl)
            {
                return req.Method == HttpMethod.Put ? Created() : NotFound(); // GET sha: файла нет
            }

            return FileContent(Sample(10));
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList();
        Assert.NotNull(client.LastRebuildTask); // 21 файл ≥ порога — пересборка поставлена
        await client.LastRebuildTask!;

        Assert.Equal(21, workouts.Count);

        var put = handler.Requests.Last();
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal(SnapshotUrl, put.RequestUri!.ToString());

        using var payload = JsonDocument.Parse(handler.RequestBodies[^1]!);
        Assert.Equal(WorkoutSnapshotStore.RebuildCommitMessage,
            payload.RootElement.GetProperty("message").GetString());
        Assert.Equal("main", payload.RootElement.GetProperty("branch").GetString());
        Assert.False(payload.RootElement.TryGetProperty("sha", out _)); // файла не было — sha нет

        var decoded = DecodeSnapshotPayload(handler.RequestBodies[^1]!);
        Assert.NotNull(decoded);
        Assert.Equal(21, decoded!.Count);
        Assert.Equal(21, decoded.Manifest.Count);
    }

    [Fact]
    public async Task Rebuild_FilesBelowThreshold_NoRebuild()
    {
        var files = Enumerable.Range(1, 4)
            .Select(i => ($"2026-11-{i:02}-ex.json", $"s{i}"))
            .ToArray();

        var (client, _, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(files));
            }

            if (uri == SnapshotUrl)
            {
                return NotFound();
            }

            return FileContent(Sample(10));
        });

        await client.ListWorkoutsAsync();

        Assert.Null(client.LastRebuildTask); // 4 < 5 — снапшот из 4 файлов не нужен
    }

    [Fact]
    public async Task Rebuild_LagAtThreshold_PutsWithCurrentSha()
    {
        var files = Enumerable.Range(1, 25)
            .Select(i => ($"2026-11-{i:02}-ex.json", $"s{i}"))
            .ToArray();
        // снапшот покрывает только первые 20 файлов: отставание 5 = порог
        var snapshot = SnapshotOf(files.Take(20).Select(f => (f.Item1, f.Item2, Sample(1))).ToArray());

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(files));
            }

            if (uri == SnapshotUrl)
            {
                // GET — и чтение снапшота, и проверка sha (ответ содержит sha "snap-sha"); PUT — запись
                return req.Method == HttpMethod.Put ? Created() : SnapshotResponse(snapshot);
            }

            return FileContent(Sample(2));
        });

        await client.ListWorkoutsAsync();
        await client.LastRebuildTask!;

        var put = handler.Requests.Last();
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal(SnapshotUrl, put.RequestUri!.ToString());

        using var payload = JsonDocument.Parse(handler.RequestBodies[^1]!);
        Assert.Equal("snap-sha", payload.RootElement.GetProperty("sha").GetString());

        var decoded = DecodeSnapshotPayload(handler.RequestBodies[^1]!);
        Assert.Equal(25, decoded!.Count); // снапшот пересобран по всей истории
    }

    [Fact]
    public async Task Rebuild_Conflict_RetriesOnceWithFreshSha()
    {
        // 25 файлов при снапшоте на 20: отставание ровно 5 = порог
        var files = Enumerable.Range(1, 25)
            .Select(i => ($"2026-11-{i:02}-ex.json", $"s{i}"))
            .ToArray();
        var snapshot = SnapshotOf(files.Take(20).Select(f => (f.Item1, f.Item2, Sample(1))).ToArray());

        var shaAttempts = 0;
        var putAttempts = 0;

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(files));
            }

            if (uri == SnapshotUrl)
            {
                if (req.Method == HttpMethod.Get)
                {
                    shaAttempts++;
                    return SnapshotResponse(snapshot, sha: $"sha-{shaAttempts}");
                }

                putAttempts++;
                return putAttempts == 1
                    ? FakeHttpHandler.Json(HttpStatusCode.Conflict, """{"message":"sha mismatch"}""")
                    : Created();
            }

            return FileContent(Sample(2));
        });

        await client.ListWorkoutsAsync();
        await client.LastRebuildTask!;

        Assert.Equal(2, putAttempts); // ровно один повтор
        // GET sha: 1-й — чтение снапшота (sha-1), 2-й — перед первым PUT (sha-2),
        // 3-й — после 409 перед повторным PUT; повторный PUT ушёл с актуальным sha
        using var payload = JsonDocument.Parse(handler.RequestBodies[^1]!);
        Assert.Equal("sha-3", payload.RootElement.GetProperty("sha").GetString());
    }

    [Fact]
    public async Task Rebuild_PutFails_ListWorkoutsUnaffected_BackoffBlocksRetry()
    {
        var files = Enumerable.Range(1, 21)
            .Select(i => ($"2026-11-{i:02}-ex.json", $"s{i}"))
            .ToArray();
        var snapshotPuts = 0;

        var (client, _, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(files));
            }

            if (uri == SnapshotUrl)
            {
                if (req.Method == HttpMethod.Put)
                {
                    snapshotPuts++;
                    return FakeHttpHandler.Json(HttpStatusCode.InternalServerError, """{"message":"boom"}""");
                }

                return NotFound();
            }

            if (req.Method == HttpMethod.Put)
            {
                return Created(); // PUT тренировки (инвалидация кэша)
            }

            if (uri.Contains("2026-12-13"))
            {
                return JsonOk("""{"name":"f.json","sha":"w-sha"}"""); // GET sha тренировки
            }

            return FileContent(Sample(10));
        });

        var workouts = (await client.ListWorkoutsAsync()).Select(w => w.Workout).ToList(); // пересборка поставлена и упала
        await client.LastRebuildTask!;
        Assert.Equal(21, workouts.Count); // ошибка снапшота не влияет на чтение
        Assert.Equal(1, snapshotPuts);

        await client.SaveWorkoutAsync(Sample(13)); // инвалидируем кэш
        await client.ListWorkoutsAsync();          // порог снова пройден...

        Assert.Equal(1, snapshotPuts);             // ...но backoff не даёт повторить PUT
    }

    [Fact]
    public async Task Rebuild_Success_DoesNotInvalidateCache()
    {
        var files = Enumerable.Range(1, 20)
            .Select(i => ($"2026-11-{i:02}-ex.json", $"s{i}"))
            .ToArray();

        var (client, handler, _) = CreateClient(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == DirectoryUrl)
            {
                return JsonOk(DirectoryListing(files));
            }

            if (uri == SnapshotUrl)
            {
                return req.Method == HttpMethod.Put ? Created() : NotFound();
            }

            return FileContent(Sample(10));
        });

        await client.ListWorkoutsAsync();
        await client.LastRebuildTask!;
        var requestsAfterRebuild = handler.Requests.Count;

        await client.ListWorkoutsAsync(); // кэш ещё действителен — новых запросов нет

        Assert.Equal(requestsAfterRebuild, handler.Requests.Count);
    }

    private static Workout Bench(int setCount) => new()
    {
        Date = new DateTime(2026, 12, 13),
        Exercises =
        [
            new Exercise
            {
                Name = "Bench Press",
                Sets = Enumerable.Range(1, setCount)
                    .Select(i => new WorkoutSet { Weight = 60m + i, Reps = 5 })
                    .ToList(),
            },
        ],
    };
}