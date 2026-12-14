# Гигиена: три копии цветов темы, имя TokenStore и английская 404-страница — чиним?

Labels: wayfinder:task
Type: task
Status: resolved
Blocked by: —
AFK: да

## Question

**Задача: закрыть три гигиенических пункта ревью 2026-12-14 (находки S10 и P6). Только механика — решений владельца не требуется.**

### 1. Цвета темы продублированы в трёх местах (S10)

Тёмный фон `#101418` и светлый `#f5f7fa` захардкожены вне app.css:

- `src/GymTracker/wwwroot/css/app.css:4` (`--bg` тёмная) и `:19` (`--bg` светлая) — источник истины;
- `src/GymTracker/wwwroot/index.html:8` (`<meta name="theme-color" content="#101418">`) и `:31` (inline-скрипт темы переключает `#f5f7fa`/`#101418`);
- `src/GymTracker/wwwroot/manifest.webmanifest:8-9` (`background_color`, `theme_color`).

Inline-скрипт и манифест не могут использовать CSS-переменные, поэтому копии неизбежны — риск в рассинхроне при смене палитры (тикет 05).

**Правка (предпочтительно a):**

- a) unit-тест в `src/GymTracker.Tests`: читает app.css, index.html и manifest.webmanifest из директории проекта (файлы доступны, сеть не нужна) и утверждает, что hex-значения совпадают с `--bg` обеих тем;
- b) либо явные комментарии-синхронизаторы у каждой копии («значение должно совпадать с --bg в app.css»). Минимум — один из двух; тест надёжнее.

**Не брать:** `GithubApiException` (`src/GymTracker/Services/GithubExceptions.cs:4`) без `sealed` — ревью признало это нормой для базового класса с наследниками; не менять.

### 2. Имя TokenStore не соответствует содержимому (S10)

`src/GymTracker/Services/TokenStore.cs:23-57` — класс по имени «про токен», но хранит token+owner+repo+branch (ключи :31-34; `LoadAsync` :66-79 возвращает `GitHubCredentials` :6-15). XML-doc класса (:17-22) при этом точный («Хранилище fine-grained PAT и настроек репозитория»), и map.md:36 (тикет 02) уже фиксирует имя как «TokenStore (PAT + owner/repo/branch в localStorage)».

**Правка (выбрать одно):**

- a) переименовать в `GitHubSettingsStore` (или согласованное имя) — обновить DI-регистрацию (`Program.cs`), все использования (GitHubClient, Settings.razor, SettingsSaver, тесты);
- b) сознательно оставить имя — тогда одна строка в map.md («Decisions so far»), что имя принято как есть, код не трогать.

### 3. Дефолт debounce 2 с не зафиксирован тестом (P7)

`src/GymTracker.Tests/WorkoutAutosaverTests.cs:14` использует `FastDebounce = 50ms`; `DefaultDebounce = 2s` (`src/GymTracker/Services/WorkoutAutosaver.cs:32`) не проверяется ни одним тестом. Тикет 03: «debounce 2 с» — это требование, а не реализация.

**Правка:** unit-тест, что `DefaultDebounce == TimeSpan.FromSeconds(2)` (или что конструктор без явного debounce берёт 2 с). Механика debounce (таймер) уже покрыта FastDebounce-тестами; фиксируется именно значение дефолта.

### 4. 404-страница на английском (P6, `src/GymTracker/Pages/NotFound.razor:4-5`)

`<h1>Not Found</h1>` + «Sorry, the content you are looking for does not exist.» — англоязычный текст из шаблона scaffold'а (коммит 5a5f894), нарушает конвенцию CLAUDE.md «Язык интерфейса — русский». Заменить на русский (например, «Страница не найдена» + короткое пояснение и ссылку на главную); маршрут `/not-found` и layout не менять. Впопутно взглянуть на `#blazor-error-ui` (`index.html:131-135`) — тоже английский; локализовать в этом тикете только если правка однострочная, иначе не расширять скоуп.

### Критерии приёмки

- `dotnet build src/GymTracker` — 0 ошибок, 0 warnings.
- `dotnet test` — все зелёные (сейчас 218 + новые тесты).
- Пункт 1: механика защиты от рассинхрона цветов существует и зелёная (тест) либо комментарии на месте.
- Пункт 2: имя соответствует содержимому ИЛИ решение «оставить» записано в map.md.
- Пункт 3: тест на `DefaultDebounce == 2s` существует и зелёный.
- Пункт 4: /not-found рендерится по-русски (headless-проверка или ревью кода); остальные страницы не затронуты.
- map.md: результат тикета добавлен в «Decisions so far» (если выбран вариант «оставить имя TokenStore» и/или локализация blazor-error-ui), запись в «Открытые тикеты» очищена.

Источник: ревью 2026-12-14 (находки S10, P6)

## Resolution (2026-12-14, AFK-сессия wayfinder)

Все четыре пункта закрыты; решений владельца не потребовалось (выбор a/«оставить» в п. 2 — механический, сделан агентом).

1. **Цвета (S10) — вариант (a), тест.** Новый `src/GymTracker.Tests/ThemeColorSyncTests.cs`: парсит оба `--bg` из app.css (:root — тёмный, блок `html[data-theme="light"]` — светлый) и утверждает совпадение копий: index.html (meta `theme-color` = тёмный + ternary inline-скрипта `'<light>' : '<dark>'`) и manifest.webmanifest (`background_color`/`theme_color` = тёмный). Файлы читаются из директории проекта обходом от `AppContext.BaseDirectory` вверх — сеть и csproj не трогаются. Комментарии-синхронизаторы (b) не понадобились. `GithubApiException` без `sealed` — не тронут (по ревью — норма).
2. **TokenStore (S10) — вариант (a), переименование.** `TokenStore` → `GitHubSettingsStore` (файл `Services/GitHubSettingsStore.cs`, git mv); обновлены все ссылки: Program.cs (DI), GitHubClient, SettingsSaver, AppSettings, Settings.razor, 4 тест-файла. Ключи localStorage (`gymtracker.token/owner/repo/branch/…`) и поведение не менялись — старые настройки пользователей переживают переименование. Имя теперь соответствует содержимому (token + owner/repo/branch).
3. **Debounce (P7) — тест.** `WorkoutAutosaverTests.DefaultDebounce_IsTwoSeconds`: `WorkoutAutosaver.DefaultDebounce == TimeSpan.FromSeconds(2)`; механику таймера по-прежнему покрывают FastDebounce-тесты.
4. **/not-found (P6) — по-русски.** «Страница не найдена» + пояснение + ссылка «На главную» (`/`); маршрут и layout не тронуты. **blazor-error-ui локализован** (правка компактная — в рамках «однострочной» оговорки тикета): «Произошла непредвиденная ошибка.» + «Перезагрузить».

**Проверка:** `dotnet build src/GymTracker` — 0/0; `dotnet test` — 234/234 (231 + 3 новых: 2 цветовых + 1 debounce). Пункт 4 принят код-ревью (правка только текстовая; другие страницы не затронуты). По ходу написания тест сам поймал свою ошибку (Match.Value вместо Groups[1]) — фикстура живая.