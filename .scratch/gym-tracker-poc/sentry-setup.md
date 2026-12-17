# Sentry: пошаговая настройка (для владельца)

Sentry — бесплатное облако ошибка-мониторинга (Free tier: 5 000 событий/мес,
1 член команды, 30 дней хранения). Клиент уже подключён (`Sentry.AspNetCore.Blazor.WebAssembly`,
`builder.UseSentry` в `Program.cs`); осталось завести проект и вставить DSN.

> DSN — не секрет: он публичен by design (вшит в клиент на GitHub Pages). Злоумышленник
> с DSN может наслать мусорные события, поэтому в шаге 6 включаем лимит/фильтр.

## 1. Аккаунт

1. Открыть https://sentry.io → **Sign Up** (можно через GitHub-аккаунт).
2. Подтвердить email, выбрать тип проекта — **Other** (не JS/Python/.NET — у нас Blazor WASM).
   Платёжную карту не требуют: Free tier активируется без карты.

## 2. Создать organization + проект

1. После онбординга Sentry предложит создать **Organization** — назвать, например, `GymTracker`.
2. В organization → **Projects** → **Create Project**.
3. PLATFORM: выбрать **Other** (или **Blazor WebAssembly**, если есть в списке).
4. Имя проекта: `gymtracker`. → **Create Project**.

## 3. Взять DSN

1. В проекте → **Settings** → **Client Keys (DSN)** (или **Settings → Projects → gymtracker → Client Keys**).
2. Скопировать строку вида:
   `https://xxxxxxxx@oyyyyyyyy.ingest.us.sentry.io/zzzzzzz`
3. Это и есть `Dsn` для `SentryConfig.cs`.

## 4. Вставить DSN в код

Открыть `src/GymTracker/Services/SentryConfig.cs` и подставить в константу:

```csharp
public const string Dsn = "https://xxxxxxxx@oyyyyyyyy.ingest.us.sentry.io/zzzzzzz";
```

Пустая строка = Sentry выключен (приложение работает, ошибки никуда не уходят).

## 5. Запушить и проверить

1. Закоммитить правку, **запушить в `master` руками** (агенту пушить запрещено — см. CLAUDE.md).
   Push в `master` запускает `.github/workflows/pages.yml` → деплой на GitHub Pages.
2. Открыть https://grafsnikers.github.io/BoringGymTrackerApp/ , воспроизвести ошибку
   (например, ввести неверный токен на «Настройках» → «Проверить» — это `GithubAuthException`).
3. В Sentry → проект `gymtracker` → **Issues** — событие должно появиться в течение ~1 мин.

## 6. Защита от мусора (рекомендуется)

DSN публичен, поэтому в проекте Sentry → **Settings → Inbound Filters**:
- включить **Releases** filter (отсекает события с чужим release);
- при желании **Origin/URL filters** по домену `grafsnikers.github.io`.
Лимит Free-tier (5 000/мес) Sentry и так режет сам.

## Что уже ловится без донастройки

- **Незапланированные .NET-исключения** (в т.ч. из рендера Blazor) — integration-пакет.
- **Ошибки GitHub API / автосохранения** — `ErrorReporter` в `GitHubClient`
  (авторизация, rate-limit, троттлинг, конфликт, сеть, битый файл).
  «Ожидаемые» ветки (нет токена/репо, 404 пустого репо) намеренно НЕ репортятся.

## Возможное развитие (не сделано)

- JS-ошибки (`window.onerror` / unhandledrejection) — отдельный слой, не покрывается
  .NET-SDK; сейчас инлайн-скрипты index.html защищены try/catch, поэтому не критично.
- Breadcrumb-и (навигация/действия) — для точечной диагностики; можно добавить `ErrorReporter.Breadcrumb`.