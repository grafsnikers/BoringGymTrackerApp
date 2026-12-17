using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GymTracker.Models;

namespace GymTracker.Services;

/// <summary>
/// Сохранённая тренировка: модель + путь файла в репозитории
/// (data/&lt;date&gt;-&lt;slug&gt;.json). Путь отдаёт <see cref="GitHubClient.ListWorkoutsAsync"/>,
/// в <see cref="GitHubClient.SaveWorkoutAsync"/> передаёт тот же путь — правка
/// из /history и /record пишут в файл, из которого читали (тикет 02 карты
/// .scratch/workout-editing); JSON-формат файлов не меняется.
/// </summary>
public sealed record StoredWorkout(Workout Workout, string Path);

/// <summary>
/// Единый клиент GitHub API для GymTracker (Contents API поверх REST).
/// Токен и настройки репозитория берутся из <see cref="GitHubSettingsStore"/> перед
/// каждым запросом; весь HTTP — через внедренный HttpClient
/// (BaseAddress = https://api.github.com/), что позволяет подменять
/// HttpMessageHandler в юнит-тестах.
/// </summary>
public sealed class GitHubClient
{
    private const string DataDirectory = "data";

    /// <summary>Повторов PUT при конфликте sha достаточно одного (однопользовательский сценарий).</summary>
    private const int MaxConflictRetries = 1;

    /// <summary>Кэш списка тренировок в памяти: чтобы список упражнений/история не долбили API на каждый тап.</summary>
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(10);

    /// <summary>Пауза перед повторной попыткой пересборки снапшота после ошибки (best-effort).</summary>
    private static readonly TimeSpan RebuildBackoff = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Репозиторий не задан (пустые owner или repo): единый текст для LoadConfigAsync
    /// и проверки репозитория при сохранении настроек (тикет 18-empty-repo-vs-wrong-repo).
    /// </summary>
    internal const string RepositoryNotSetMessage =
        "Репозиторий не задан. Укажите owner и название репозитория на экране «Настройки».";

    /// <summary>
    /// 404 GET /repos/{owner}/{repo} (тикет 18): GitHub намеренно не различает
    /// «репозитория нет» и «токену нет доступа» (иначе по 404 можно вычислить
    /// существование чужого приватного репозитория), поэтому текст называет обе причины.
    /// </summary>
    internal const string RepositoryNotFoundMessage =
        "Репозиторий не найден или нет доступа к нему с этим токеном. " +
        "Проверьте название репозитория и права токена.";

    private readonly HttpClient _http;
    private readonly GitHubSettingsStore _tokens;
    private readonly WorkoutCacheStore _workoutCache;

    private IReadOnlyList<StoredWorkout>? _cache;
    private DateTimeOffset _cacheExpiresUtc;

    /// <summary>
    /// Предупреждение последнего <see cref="ListWorkoutsAsync"/>: в data/ есть
    /// файлы, которые не удалось прочитать (битый/пустой JSON) — они исключены
    /// из результата, остальные показаны. null — пропусков не было.
    /// </summary>
    public string? ListWarning { get; private set; }

    /// <summary>0/1: не более одной активной фоновой пересборки снапшота (Interlocked).</summary>
    private int _rebuildRunning;

    /// <summary>До этого момента пересборка снапшота не запускается (после неудачи).</summary>
    private DateTimeOffset _rebuildBackoffUntilUtc;

    /// <summary>
    /// Тестовый шов: последняя поставленная в фон пересборка снапшота
    /// (null — пересборка не ставилась). Продакшн-код на него не опирается.
    /// </summary>
    internal Task? LastRebuildTask { get; private set; }

    public GitHubClient(HttpClient http, GitHubSettingsStore tokens, WorkoutCacheStore workoutCache)
    {
        _http = http;
        _tokens = tokens;
        _workoutCache = workoutCache;
    }

    /// <summary>Проверить сохраненный токен: GET /user. Возвращает логин пользователя.</summary>
    public Task<string> ValidateTokenAsync() => ValidateTokenCoreAsync(null);

    /// <summary>Проверить конкретный токен (вводится в форме Настроек до сохранения). GET /user.</summary>
    public Task<string> ValidateTokenAsync(string token) => ValidateTokenCoreAsync(token);

    /// <summary>
    /// Список репозиториев, доступных токену:
    /// GET user/repos?per_page=100&affiliation=owner&amp;visibility=private.
    /// visibility=private — решение владельца 2026-12-14: fine-grained токенам GitHub
    /// всегда даёт read-доступ ко всем публичным репозиториям (by design), поэтому
    /// в списке показываем только приватные.
    /// Возвращает имена репозиториев без owner (тикет 11-repo-picker):
    /// owner определяется из токена (тикет 10-owner-from-token).
    /// </summary>
    public Task<IReadOnlyList<string>> ListReposAsync() => ListReposCoreAsync(null);

    /// <summary>Список репозиториев конкретным токеном (введённым в форме, ещё не сохранённым).</summary>
    public Task<IReadOnlyList<string>> ListReposAsync(string token) => ListReposCoreAsync(token);

    private async Task<IReadOnlyList<string>> ListReposCoreAsync(string? tokenOverride)
    {
        var token = await ResolveTokenAsync(tokenOverride);

        using var request = CreateRequest(
            HttpMethod.Get, "user/repos?per_page=100&affiliation=owner&visibility=private", token);
        using var response = await SendAsync(request);
        await EnsureSuccessAsync(response);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var repos = new List<string>();
        foreach (var element in RequireArray(document, "список репозиториев", (int)response.StatusCode))
        {
            var name = element.TryGetProperty("name", out var nameElement)
                ? nameElement.GetString()
                : null;
            if (!string.IsNullOrWhiteSpace(name))
            {
                repos.Add(name!);
            }
        }

        return repos;
    }

    /// <summary>Токен для запроса: переданный или сохранённый; нет ни того ни другого — ошибка конфигурации.</summary>
    private async Task<string> ResolveTokenAsync(string? tokenOverride)
    {
        var token = tokenOverride ?? await _tokens.GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new GithubNotConfiguredException(
                "Токен GitHub не задан. Введите fine-grained PAT на экране «Настройки».");
        }

        return token.Trim();
    }

    /// <summary>
    /// Проверить, что репозиторий существует и доступен токену (тикет 18):
    /// GET /repos/{owner}/{repo}. Вызывается экраном «Настройки» перед сохранением:
    /// без этой проверки опечатка в имени репозитория выглядела бы как «тренировок
    /// пока нет» (404 листинга data/ — намеренно не ошибка, ListDirectoryAsync).
    /// Пустые owner/repo — ошибка конфигурации, запрос при этом не отправляется.
    /// Прочие 404 (репозитория нет либо токену нет доступа) — <see cref="GithubNotFoundException"/>
    /// с текстом про обе причины; явный rate limit (Remaining=0) распознаётся раньше
    /// и сообщается как лимит, а не как «репозиторий не найден».
    /// </summary>
    public async Task CheckRepositoryAsync(string owner, string repo, string token)
    {
        EnsureRepositoryConfigured(owner, repo);

        using var request = CreateRequest(HttpMethod.Get, $"repos/{owner}/{repo}", token);
        using var response = await SendAsync(request);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // 404 с исчерпанным лимитом — это лимит, а не «репозитория нет»:
            // смотрим именно Remaining=0, потому что заголовки лимита GitHub
            // присылает у всех ответов (ср. TryGetSnapshotAsync)
            if (IsRateLimited(response))
            {
                throw BuildRateLimitException(response);
            }

            throw new GithubNotFoundException(RepositoryNotFoundMessage);
        }

        await EnsureSuccessAsync(response);
    }

    private async Task<string> ValidateTokenCoreAsync(string? tokenOverride)
    {
        var token = await ResolveTokenAsync(tokenOverride);

        using var request = CreateRequest(HttpMethod.Get, "user", token);
        using var response = await SendAsync(request);
        await EnsureSuccessAsync(response);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty("login", out var login)
            ? login.GetString() ?? string.Empty
            : string.Empty;
    }

    /// <summary>
    /// Все тренировки из каталога data/ (от новых к старым). Читается через
    /// снапшот истории (data/snapshots/latest.json, паттерн snapshot + log):
    /// листинг каталога отдаёт blob-sha каждого файла; сверка с манифестом
    /// снапшота позволяет не перечитывать неизменившиеся файлы поодиночному
    /// GET'у — расходящиеся sha и новые файлы дочитываются отдельными GET'ами.
    /// Снапшота нет (404/битый) — прежнее поведение: GET на каждый файл.
    /// Результат кэшируется в памяти на короткое время (CacheTtl) и после успеха
    /// записывается в зеркало между сессиями (WorkoutCacheStore) — страницы при
    /// холодном открытии рендерят его через <see cref="GetCachedWorkoutsAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<StoredWorkout>> ListWorkoutsAsync()
    {
        if (_cache is not null && DateTimeOffset.UtcNow < _cacheExpiresUtc)
        {
            return _cache;
        }

        // старое предупреждение не висит после нового чтения (и не показывается рядом с новой ошибкой)
        ListWarning = null;
        var config = await LoadConfigAsync();
        var entries = await ListDirectoryAsync(config, DataDirectory);

        var files = new List<WorkoutSnapshotStore.FileEntry>();
        foreach (var entry in entries)
        {
            if (!entry.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            files.Add(new WorkoutSnapshotStore.FileEntry(entry.Path, entry.Sha));
        }

        if (files.Count == 0)
        {
            // каталог data/ пуст или отсутствует: снапшот не читаем и не пересобираем
            _cache = new List<StoredWorkout>();
            _cacheExpiresUtc = DateTimeOffset.UtcNow.Add(CacheTtl);
            ListWarning = null;
            await _workoutCache.SaveAsync(config.Owner, config.Repo, _cache); // зеркало тоже пустеет
            return _cache;
        }

        var snapshot = await TryGetSnapshotAsync(config);
        var reconciled = WorkoutSnapshotStore.Reconcile(files, snapshot);

        var shaByPath = files.ToDictionary(f => f.Path, f => f.Sha);
        var collected = new List<WorkoutSnapshotStore.SnapshotEntry>(reconciled.Known);
        var skipped = new List<string>();
        foreach (var path in reconciled.PathsToFetch)
        {
            try
            {
                var workout = await GetFileContentAsync(config, path);
                if (workout is not null)
                {
                    collected.Add(new WorkoutSnapshotStore.SnapshotEntry(path, shaByPath[path], workout));
                }
            }
            catch (Exception ex) when (ex is JsonException or FormatException
                or GithubApiException { StatusCode: 200 })
            {
                // Пропускается ТОЛЬКО «битый файл»: невалидный JSON, невалидный base64
                // или пустое содержимое (GithubApiException со статусом 200 из
                // GetFileContentAsync). 404/401/403/5xx — не «битый файл», проходят
                // наверх как до батча (находка верификации 2026-12-16).
                // Битый файл — признак порчи данных: репортим в Sentry, но чтение не прерываем.
                ErrorReporter.Report(ex);
                skipped.Add(path);
            }
        }

        ListWarning = skipped.Count > 0
            ? $"Не удалось прочитать {RussianPluralization.Pluralize(skipped.Count, "файл", "файла", "файлов")} " +
              $"в data/ — они исключены из результата."
            : null;

        // путь файла — часть результата (тикет 02 карты workout-editing): правка
        // пишет в тот файл, из которого читали; наружу путь отдаётся здесь
        var workouts = collected.Select(e => new StoredWorkout(e.Workout, e.Path)).ToList();
        workouts.Sort((a, b) => b.Workout.Date.CompareTo(a.Workout.Date));

        _cache = workouts;
        _cacheExpiresUtc = DateTimeOffset.UtcNow.Add(CacheTtl);

        // зеркало между сессиями: следующий холодный старт отрендерит этот список сразу
        await _workoutCache.SaveAsync(config.Owner, config.Repo, workouts);

        ScheduleRebuild(config, snapshot, files.Count, collected);
        return _cache;
    }

    /// <summary>
    /// Последнее успешное чтение <see cref="ListWorkoutsAsync"/> из localStorage
    /// (зеркало, ключ gymtracker.cache.v1): страницы при открытии рендерят его
    /// сразу, не дожидаясь сети (stale-while-revalidate), свежее чтение
    /// перезаписывает зеркало. Валидация — owner/repo сверяются с настройками
    /// (смена репозитория → null); битый JSON или отсутствие ключа → null.
    /// Никогда не бросает: нет настроек — сверять не с чем, возвращаем null.
    /// </summary>
    public async Task<IReadOnlyList<StoredWorkout>?> GetCachedWorkoutsAsync()
    {
        var credentials = await _tokens.LoadAsync();
        if (string.IsNullOrWhiteSpace(credentials.Owner) || string.IsNullOrWhiteSpace(credentials.Repo))
        {
            return null;
        }

        return await _workoutCache.LoadAsync(credentials.Owner, credentials.Repo);
    }

    /// <summary>Прочитать одну тренировку по пути в репозитории (data/&lt;file&gt;.json).</summary>
    public async Task<Workout?> GetWorkoutAsync(string path)
    {
        var config = await LoadConfigAsync();
        return await GetFileContentAsync(config, path);
    }

    /// <summary>
    /// Сохранить тренировку: PUT contents data/&lt;date&gt;-&lt;slug&gt;.json
    /// (message "workout: &lt;date&gt;" + base64(JSON) + branch; sha при обновлении).
    /// При 409/устаревшем sha — один повтор: GET (новый sha) + PUT.
    /// После успеха — инвалидация кэша в памяти и обновление зеркала
    /// между сессиями (<see cref="UpdateMirrorAfterSaveAsync"/>).
    /// </summary>
    public async Task SaveWorkoutAsync(Workout workout, string? path = null)
    {
        var config = await LoadConfigAsync();
        // путь без аргумента — первая запись файла: slug из имени первого
        // упражнения (как и было); правка и /record передают путь файла, из
        // которого читали (тикет 02 карты workout-editing)
        path ??= WorkoutFileName.BuildPath(
            workout.Date,
            workout.Exercises.Count > 0 ? workout.Exercises[0].Name : null);
        var message = $"workout: {workout.Date:yyyy-MM-dd}";

        await PutFileWithRetryAsync(
            config, path, message, WorkoutJson.Serialize(workout));
        _cache = null; // инвалидируем кэш списка после записи
        await UpdateMirrorAfterSaveAsync(config, path, workout);
    }

    /// <summary>
    /// Обновить зеркало между сессиями после успешной записи (находка верификации
    /// 2026-12-17): иначе зеркало отстаёт от собственных сохранений, и следующий
    /// холодный старт префиллит /record устаревшим телом — автосейв затрёт файл
    /// сегодняшней тренировки. Элемента нет (новый файл) — вставка в порядке
    /// «от новых к старым»; зеркала нет (ещё не читали / другой репозиторий) —
    /// не создаём частичное зеркало: холодный старт сделает полное чтение.
    /// Best-effort: ошибка зеркала не ломает сохранение.
    /// </summary>
    private async Task UpdateMirrorAfterSaveAsync(GitHubConfig config, string path, Workout workout)
    {
        try
        {
            var mirror = await _workoutCache.LoadAsync(config.Owner, config.Repo);
            if (mirror is null)
            {
                return;
            }

            var updated = mirror.ToList();
            var entry = new StoredWorkout(workout, path);
            var index = updated.FindIndex(s => s.Path == path);
            if (index >= 0)
            {
                updated[index] = entry;
            }
            else
            {
                // порядок «от новых к старым» (компаратор ListWorkoutsAsync):
                // вставка перед ПЕРВЫМ более старым; более старых нет — в конец
                var position = updated.FindIndex(s => s.Workout.Date < workout.Date);
                updated.Insert(position < 0 ? updated.Count : position, entry);
            }

            await _workoutCache.SaveAsync(config.Owner, config.Repo, updated);
        }
        catch (Exception)
        {
            // best-effort: зеркало обновится при следующем успешном чтении
        }
    }

    // ---- Снапшот истории (snapshot + log) ----

    /// <summary>
    /// Прочитать снапшот data/snapshots/latest.json. Любая неудача (404, ошибка,
    /// битый JSON/base64) — это null («снапшота нет»), чтение откатится на
    /// пофайловый путь; единственное исключение — явный rate limit (Remaining=0),
    /// его пробрасываем наверх. Отдельно: 404 с заголовками лимита здесь НЕ
    /// считаем rate limit — в реальном GitHub rate-заголовки есть у всех
    /// ответов, а 404 снапшота — нормальный случай «снапшота ещё нет».
    /// </summary>
    private async Task<WorkoutSnapshot?> TryGetSnapshotAsync(GitHubConfig config)
    {
        HttpResponseMessage response;
        try
        {
            using var request = CreateRequest(
                HttpMethod.Get, ContentsUrl(config, WorkoutSnapshotStore.SnapshotPath), config.Token);
            response = await SendAsync(request);
        }
        catch (GithubNetworkException)
        {
            return null; // нет связи — читаем по старому пофайловому пути
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                // 404 (снапшота нет) и прочие ошибки — fallback на пофайловое чтение;
                // наверх пробрасываем только явный лимит (Remaining=0). Проверка
                // стоит ПОСЛЕ isSuccess: у успешного 200 Remaining может быть 0,
                // и это не ошибка чтения.
                if (IsRateLimited(response))
                {
                    throw BuildRateLimitException(response);
                }

                return null;
            }

            try
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (!document.RootElement.TryGetProperty("content", out var contentElement))
                {
                    return null;
                }

                var content = contentElement.GetString();
                if (string.IsNullOrWhiteSpace(content))
                {
                    return null;
                }

                return WorkoutSnapshotJson.Deserialize(Encoding.UTF8.GetString(Convert.FromBase64String(content)));
            }
            catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
            {
                return null; // битый снапшот = «снапшота нет»
            }
        }
    }

    /// <summary>
    /// Поставить фоновую best-effort пересборку снапшота, если она нужна
    /// (порог RebuildThreshold или снапшота нет, а файлов уже не меньше порога).
    /// Данные для сборки захватываются заранее — ре-листинга внутри нет.
    /// Корректность чтения не зависит от результата: за него отвечает sha-сверка.
    /// </summary>
    private void ScheduleRebuild(
        GitHubConfig config,
        WorkoutSnapshot? snapshot,
        int fileCount,
        IReadOnlyList<WorkoutSnapshotStore.SnapshotEntry> collected)
    {
        if (!WorkoutSnapshotStore.NeedsRebuild(fileCount, snapshot))
        {
            return;
        }

        if (DateTimeOffset.UtcNow < _rebuildBackoffUntilUtc)
        {
            return; // предыдущая попытка упала — не долбим API
        }

        if (Interlocked.Exchange(ref _rebuildRunning, 1) == 1)
        {
            return; // пересборка уже идёт
        }

        var snapshotToWrite = WorkoutSnapshotStore.BuildSnapshot(collected);
        LastRebuildTask = RebuildGuardedAsync(config, snapshotToWrite);
    }

    private async Task RebuildGuardedAsync(GitHubConfig config, WorkoutSnapshot snapshot)
    {
        try
        {
            await PutSnapshotAsync(config, snapshot);
        }
        catch (Exception)
        {
            // best-effort: ошибка снапшота не ломает чтение и не видна пользователю
            _rebuildBackoffUntilUtc = DateTimeOffset.UtcNow.Add(RebuildBackoff);
        }
        finally
        {
            Interlocked.Exchange(ref _rebuildRunning, 0);
        }
    }

    /// <summary>
    /// PUT снапшота: тот же механизм, что у тренировки (<see cref="PutFileWithRetryAsync"/>).
    /// Кэш списка (_cache) НЕ инвалидируем — снапшот не является тренировочным файлом.
    /// </summary>
    private Task PutSnapshotAsync(GitHubConfig config, WorkoutSnapshot snapshot) =>
        PutFileWithRetryAsync(
            config,
            WorkoutSnapshotStore.SnapshotPath,
            WorkoutSnapshotStore.RebuildCommitMessage,
            WorkoutSnapshotJson.Serialize(snapshot));

    /// <summary>
    /// Единый PUT файла в репозиторий (тикет 20, дубль S2): GET текущего sha
    /// (404 — файла нет, PUT без sha создаст его) → PUT (message + base64(JSON)
    /// + branch + sha) → при 409/устаревшем sha один повтор с новым sha.
    /// Типы ошибок — как раньше: исчерпанные ретраи и прочие ответы проходят
    /// через <see cref="EnsureSuccessAsync"/> (Conflict → <see cref="GithubConflictException"/> и т.д.).
    /// </summary>
    private async Task PutFileWithRetryAsync(
        GitHubConfig config, string path, string message, string json)
    {
        var contentBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

        for (var attempt = 0; ; attempt++)
        {
            var sha = await TryGetShaAsync(config, path);
            // using var в цикле диспоузит на каждой итерации (находка ревью 2026-12-16)
            using var request = CreatePutRequest(config, path, message, contentBase64, sha);
            using var response = await SendAsync(request);

            if (response.StatusCode == HttpStatusCode.Conflict && attempt < MaxConflictRetries)
            {
                // устаревший sha — перечитать файл (GET) и повторить PUT в следующей итерации
                continue;
            }

            await EnsureSuccessAsync(response);
            return;
        }
    }

    private async Task<GitHubConfig> LoadConfigAsync()
    {
        var credentials = await _tokens.LoadAsync();

        if (string.IsNullOrWhiteSpace(credentials.Token))
        {
            throw new GithubNotConfiguredException(
                "Токен GitHub не задан. Введите fine-grained PAT на экране «Настройки».");
        }

        EnsureRepositoryConfigured(credentials.Owner, credentials.Repo);

        return new GitHubConfig(credentials.Token, credentials.Owner, credentials.Repo, credentials.Branch);
    }

    /// <summary>
    /// Проверка owner/repo перед подстановкой в URL (общая для <see cref="LoadConfigAsync"/>
    /// и <see cref="CheckRepositoryAsync"/>): пустые значения — «репозиторий не задан»,
    /// а пробелы и управляющие символы сделали бы запрос невалидным (сырой Uri/FormatException) —
    /// в обоих случаях просим исправить настройки вместо невнятной ошибки API.
    /// </summary>
    private static void EnsureRepositoryConfigured(string owner, string repo)
    {
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo))
        {
            throw new GithubNotConfiguredException(RepositoryNotSetMessage);
        }

        if (!IsSafeRepoSegment(owner) || !IsSafeRepoSegment(repo))
        {
            throw new GithubNotConfiguredException(
                "Некорректные owner или репозиторий в настройках: допустимы только буквы, цифры, " +
                "дефис, точка и нижнее подчёркивание. Проверьте значения на экране «Настройки».");
        }
    }

    private static bool IsSafeRepoSegment(string value) =>
        value.All(ch => ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9'
            or '-' or '.' or '_');

    /// <summary>Corpus JSON-ответа обязан быть списком (каталог файлов или репозиториев).</summary>
    private static IEnumerable<JsonElement> RequireArray(JsonDocument document, string what, int status)
    {
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new GithubApiException($"Неожиданный ответ GitHub: {what} — не список.", status);
        }

        return document.RootElement.EnumerateArray();
    }

    private async Task<List<ContentEntry>> ListDirectoryAsync(GitHubConfig config, string directory)
    {
        var url = $"{config.RepoUrl}/contents/{directory}?ref={Uri.EscapeDataString(config.Branch)}";
        using var request = CreateRequest(HttpMethod.Get, url, config.Token);
        using var response = await SendAsync(request);

        // репозиторий только что создан — каталога data/ еще нет: это не ошибка,
        // тренировок просто нет (первый PUT создаст файл и каталог)
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new List<ContentEntry>();
        }

        await EnsureSuccessAsync(response);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var entries = new List<ContentEntry>();
        foreach (var element in RequireArray(document, $"каталог {directory}", (int)response.StatusCode))
        {
            var name = element.TryGetProperty("name", out var nameElement)
                ? nameElement.GetString() ?? string.Empty
                : string.Empty;
            var path = element.TryGetProperty("path", out var pathElement)
                ? pathElement.GetString() ?? name
                : name;
            // blob-sha содержимого: листинг отдаёт его бесплатно — ключ сверки
            // снапшота истории (у подстрок-каталогов поля может не быть)
            var sha = element.TryGetProperty("sha", out var shaElement)
                ? shaElement.GetString() ?? string.Empty
                : string.Empty;
            entries.Add(new ContentEntry(name, path, sha));
        }

        return entries;
    }

    private async Task<Workout?> GetFileContentAsync(GitHubConfig config, string path)
    {
        using var request = CreateRequest(HttpMethod.Get, ContentsUrl(config, path), config.Token);
        using var response = await SendAsync(request);
        await EnsureSuccessAsync(response);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var content = document.RootElement.TryGetProperty("content", out var contentElement)
            ? contentElement.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new GithubApiException($"Файл тренировки {path} пуст или не читается.", 200);
        }

        // Contents API отдает base64; .NET игнорирует пробельные символы при декодировании
        var bytes = Convert.FromBase64String(content);
        var json = Encoding.UTF8.GetString(bytes);
        var workout = WorkoutJson.Deserialize(json);

        if (workout is null)
        {
            throw new GithubApiException($"Файл тренировки {path} поврежден: не удалось разобрать JSON.", 200);
        }

        return workout;
    }

    /// <summary>Текущий sha файла (null — файла нет, будет создан).</summary>
    private async Task<string?> TryGetShaAsync(GitHubConfig config, string path)
    {
        using var request = CreateRequest(HttpMethod.Get, ContentsUrl(config, path), config.Token);
        using var response = await SendAsync(request);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null; // файла еще нет — PUT без sha создаст его
        }

        await EnsureSuccessAsync(response);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty("sha", out var shaElement)
            ? shaElement.GetString()
            : null;
    }

    private HttpRequestMessage CreatePutRequest(
        GitHubConfig config, string path, string message, string contentBase64, string? sha)
    {
        var payload = new Dictionary<string, object?>
        {
            ["message"] = message,
            ["content"] = contentBase64,
            ["branch"] = config.Branch,
        };

        if (!string.IsNullOrEmpty(sha))
        {
            payload["sha"] = sha;
        }

        var request = CreateRequest(HttpMethod.Put, ContentsUrl(config, path), config.Token);
        request.Content = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        return request;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativeUrl, string token)
    {
        var request = new HttpRequestMessage(method, relativeUrl);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return request;
    }

    /// <summary>
    /// URL файла Contents API с ?ref=настроенной ветки. Без ref GET читает
    /// default-ветку (main): на не-default ветке sha «терялся» (404 с main),
    /// PUT уходил без sha и GitHub отвечал 422 «sha wasn't supplied», хотя
    /// файл уже лежал в настроенной ветке.
    /// </summary>
    private static string ContentsUrl(GitHubConfig config, string path) =>
        $"{config.RepoUrl}/contents/{path}?ref={Uri.EscapeDataString(config.Branch)}";

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        try
        {
            return await _http.SendAsync(request);
        }
        catch (HttpRequestException ex)
        {
            var wrapped = new GithubNetworkException(
                $"Нет связи с GitHub: {ex.Message}. Проверьте интернет-соединение.", ex);
            // Сеть часто отсутствует (offline) — это Warning, не Error (см. ErrorReporter.LevelFor).
            ErrorReporter.Report(wrapped);
            throw wrapped;
        }
    }

    /// <summary>
    /// Обёртка над <see cref="EnsureSuccessCoreAsync"/>: любая типизированная ошибка
    /// GitHub API уходит в Sentry (ожидаемые ветки NotConfigured/NotFound отсеивает
    /// <see cref="ErrorReporter"/>), затем пробрасывается наверх — поведение не меняется.
    /// </summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        try
        {
            await EnsureSuccessCoreAsync(response);
        }
        catch (Exception ex)
        {
            ErrorReporter.Report(ex);
            throw;
        }
    }

    private static async Task EnsureSuccessCoreAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var status = (int)response.StatusCode;
        var apiMessage = await TryReadApiMessageAsync(response);

        // Троттлинг отделяем от лимита до разбора статусов: 403 приходит и на
        // нехватку прав, и на secondary limit, и на abuse detection.
        if (IsThrottled(response, apiMessage))
        {
            throw BuildThrottleException(response, status);
        }

        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                throw new GithubAuthException(
                    "GitHub отклонил токен: PAT невалидный или отозван. Проверьте токен на экране «Настройки».");

            case HttpStatusCode.Forbidden when IsRateLimited(response):
                throw BuildRateLimitException(response);

            case HttpStatusCode.Forbidden:
                // fine-grained PAT без нужных прав: GitHub не всегда присылает
                // заголовки лимита — сообщение всё равно подсказываем по-русски
                throw new GithubApiException(
                    apiMessage is not null && apiMessage.Contains("rate limit", StringComparison.OrdinalIgnoreCase)
                        ? "Превышен лимит запросов к GitHub API (5000 запросов в час). Подождите сброса лимита."
                        : $"GitHub отклонил запрос (403): не хватает прав токена или запрос заблокирован. " +
                          $"Проверьте права токена: один репозиторий, Contents: Read and write.",
                    403);

            case HttpStatusCode.NotFound:
                // НЕ «любой 404 с заголовками лимита»: GitHub присылает X-RateLimit-*
                // у всех ответов, поэтому лимитом считается только явный Remaining=0
                // (ср. CheckRepositoryAsync). Иначе «нет такой ветки/файла/репозитория»
                // и «нет прав у токена» показывались бы как «превышен лимит запросов».
                if (IsRateLimited(response))
                {
                    throw BuildRateLimitException(response);
                }

                throw new GithubNotFoundException(
                    apiMessage ?? "Не найдено на GitHub: проверьте репозиторий и путь к файлу.");

            case HttpStatusCode.Conflict:
                throw new GithubConflictException(
                    apiMessage ?? "Конфликт при обновлении файла на GitHub (sha устарел).");

            default:
                throw new GithubApiException(
                    apiMessage ?? $"GitHub ответил ошибкой {status}.", status);
        }
    }

    private static string FormatDuration(TimeSpan duration) =>
        duration.TotalMinutes >= 1
            ? $"{(int)duration.TotalMinutes} мин"
            : $"{Math.Max(1, duration.Seconds)} с";

    /// <summary>
    /// Исчерпан ли часовой лимит запросов: 403 + X-RateLimit-Remaining: 0.
    /// Именно Remaining=0, а не наличие заголовков — GitHub присылает
    /// X-RateLimit-* у практически всех ответов (и у 200, и у 404).
    /// </summary>
    private static bool IsRateLimited(HttpResponseMessage response) =>
        response.Headers.TryGetValues("X-RateLimit-Remaining", out var values)
        && values.FirstOrDefault() == "0";

    /// <summary>
    /// Временный троттлинг GitHub: 429 либо 403 с явным «secondary rate limit» /
    /// «abuse detection» в message. Проходит через минуты и к часовому окну
    /// 5000 запросов отношения не имеет — свой текст ошибки.
    /// </summary>
    private static bool IsThrottled(HttpResponseMessage response, string? apiMessage) =>
        response.StatusCode == (HttpStatusCode)429
        || (response.StatusCode == HttpStatusCode.Forbidden && apiMessage is not null
            && (apiMessage.Contains("secondary rate limit", StringComparison.OrdinalIgnoreCase)
                || apiMessage.Contains("abuse detection", StringComparison.OrdinalIgnoreCase)));

    private static GithubThrottledException BuildThrottleException(
        HttpResponseMessage response, int status)
    {
        var delay = TryGetRetryAfter(response);
        DateTimeOffset? retryAt = delay is { } value ? DateTimeOffset.UtcNow.Add(value) : null;
        var text = "GitHub временно ограничил частоту запросов — повторите через несколько минут. " +
                   "Это не превышение часового лимита в 5000 запросов.";
        if (delay is { } wait && wait > TimeSpan.Zero)
        {
            text = $"GitHub временно ограничил частоту запросов — повторите через " +
                   $"{FormatDuration(wait)}. Это не превышение часового лимита в 5000 запросов.";
        }

        return new GithubThrottledException(text, status, retryAt);
    }

    /// <summary>
    /// Retry-After в секундах (GitHub присылает дельту в секундах; HTTP-date не
    /// поддерживается — при неразбираемом значении просто нет оценки задержки).
    /// </summary>
    private static TimeSpan? TryGetRetryAfter(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Retry-After", out var values))
        {
            return null;
        }

        return long.TryParse(values.FirstOrDefault(), out var seconds) && seconds >= 0
            ? TimeSpan.FromSeconds(seconds)
            : null;
    }

    private static GithubRateLimitException BuildRateLimitException(HttpResponseMessage response)
    {
        int? remaining = null;
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remainingValues)
            && int.TryParse(remainingValues.FirstOrDefault(), out var remainingValue))
        {
            remaining = remainingValue;
        }

        DateTimeOffset? resetAt = null;
        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var resetValues)
            && long.TryParse(resetValues.FirstOrDefault(), out var resetUnix)
            && resetUnix > 0)
        {
            resetAt = DateTimeOffset.FromUnixTimeSeconds(resetUnix);
        }

        var message = "Превышен лимит запросов к GitHub API (5000 запросов в час).";
        if (remaining is not null)
        {
            message += $" Остаток запросов в текущем окне: {remaining}.";
        }

        if (resetAt is not null)
        {
            var remainingTime = resetAt.Value - DateTimeOffset.UtcNow;
            message += remainingTime > TimeSpan.Zero
                ? $" Лимит обновится через {FormatDuration(remainingTime)} (в {resetAt.Value.LocalDateTime:HH:mm})."
                : $" Лимит сбрасывается в {resetAt.Value.LocalDateTime:HH:mm}.";
        }

        return new GithubRateLimitException(message, remaining, resetAt);
    }

    private static async Task<string?> TryReadApiMessageAsync(HttpResponseMessage response)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("message", out var message)
                ? message.GetString()
                : null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private sealed record GitHubConfig(string Token, string Owner, string Repo, string Branch)
    {
        public string RepoUrl => $"repos/{Owner}/{Repo}";
    }

    private sealed record ContentEntry(string Name, string Path, string Sha);
}