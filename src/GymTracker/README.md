# GymTracker (POC)

Личный трекер силовых тренировок. Blazor WebAssembly (.NET 11), mobile-first, без сервера:
данные — JSON-файлы `data/<date>-<slug>.json` в приватном GitHub-репозитории через REST API,
каждый автосохранение подхода — один API-коммит. Карта решений — `.scratch/gym-tracker-poc/map.md`.

## Запуск

```bash
cd src/GymTracker
dotnet run
```

- Локально: http://localhost:5264
- С телефона в той же Wi-Fi сети: **http://&lt;IP-компьютера&gt;:5264**
  (узнать IP: `ipconfig`; порты открой в брандмауэре при первом запросе).

Сервер слушает и `https://0.0.0.0:5265` (launchSettings), но в POC https не требуется:
Service Worker в приложении нет, `crypto.subtle` не используется. Порт — задел на будущее
(например, PWA с Service Worker'у понадобится secure context).

## Что реализовано

- `Pages/Record.razor` — запись тренировки: упражнения и подходы, автосохранение
  (debounce 2 с → PUT), подсказки названий из каталога и истории (тикеты 03, 06–09, 13–15)
- `Pages/History.razor`, `Pages/Exercises.razor` — список тренировок и история по упражнению
  (чтение через снапшот `data/snapshots/latest.json`, тикет 10); выбор тренировки — в `?date=`,
  упражнения — в `?name=` (`Services/ExerciseLink.cs` — общий дом URI)
- `Pages/History.razor` + `Services/WorkoutDraft.cs` — режим правки сохранённой тренировки
  (числа сета, удаление сета/упражнения, переименование; карта `.scratch/workout-editing`):
  черновик + валидация — чистый `WorkoutDraft`, запись — один PUT в тот файл, из которого
  читали (`StoredWorkout.Path`); правка/удаление тоже создают API-коммиты
- `Services/ExerciseChart.cs` + `Shared/ExerciseChartCard.razor` — график результатов упражнения
  (Метрики Вес/Повторы/Объём, Период, Кроссхейр; спека `.scratch/exercise-chart/spec.md`)
- `Pages/Settings.razor` — fine-grained PAT (localStorage), выбор репозитория, owner из токена,
  проверка репозитория при сохранении, переключатель тёмной/светлой темы
- `Services/GitHubClient.cs` — весь доступ к GitHub: Contents API PUT с sha-ретраем при 409,
  типизированные ошибки (401/403/rate-limit/offline)
- `Services/ExerciseCatalog.cs` — захардкоженный каталог из 40 упражнений (единственный
  источник канонических имён, синонимов и мышечных групп)
- `Layout/NavMenu.razor` — нижняя таб-навигация; тема — CSS-переменные (`wwwroot/css/app.css`)