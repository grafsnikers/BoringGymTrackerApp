# Map: GymTracker POC

Labels: wayfinder:map

## Destination

Работающее POC-приложение GymTracker: Blazor WebAssembly (.NET 11), mobile-first, открывается локально (`dotnet run` / статический сервер, на телефоне — по IP в той же сети). Запись тренировки с автосохранением каждого подхода и просмотр истории (список тренировок + история по упражнению). Данные — JSON-файлы в приватном GitHub-репо через API, сервера нет.

## Notes

- Domain: личный трекер силовых тренировок (жим лежа и т.п.). Модель POC: Workout { date, exercises: [{ name, sets: [{ weight, reps }] }] }.
- Трекер: local-markdown (`.scratch/gym-tracker-poc/`).
- Принятые ограничения (решения владельца):
  - Хостинг не в POC: исходники и данные в одном **приватном** репо; POC запускается локально. gh-pages и публичный репо под код — следующий этап, за пределами карты.
  - Аутентификация в GitHub: fine-grained PAT, вводится один раз на экране настроек, хранится в localStorage. (Никаких hardcoded токенов.)
  - Framework: .NET 11 SDK (на машине: 8.0.428, 9.0.124/321, 11.0.101).
  - Запись: автосохранение каждого подхода (commit на подход).
  - Хранилище: один JSON-файл на тренировку (`data/<date>-<slug>.json` через Contents API).
  - История по упражнению: выбор из списка упражнений, посчитанного из сохранённых тренировок.
- gh CLI не установлен; dotnet SDK есть.
- Skills: research (для fact-finding), grilling/domain-modeling при неясностях.

## Decisions so far

- [Исследование: GitHub как БД из браузера](research-github-as-db.md): isomorphic-git отклонён (нет CORS на git-endpoints github.com, нужен прокси); выбран fine-grained PAT + REST API (Contents PUT на каждый автосейв; Git Data API — если понадобится полноценный multi-file commit); CORS у api.github.com подтверждён; OAuth device flow из WASM не работает — только PAT в localStorage.
- [Scaffold: Blazor WASM проект GymTracker](issues/01-scaffold-blazor-wasm.md): проект `src/GymTracker` (.NET 11) создан и собирается; mobile-first каркас (тёмная тема, нижняя таб-навигация, 4 страницы-заглушки); запуск `dotnet run` → http://localhost:5264, с телефона — по IP в LAN; gh-pages не в POC.

## Not yet specified

- Структура данных файла тренировки и формат имени файла — выводится из модели POC в тикете «GitHubClient» (research уже дал базу).

## Out of scope

- gh-pages / публичный хостинг кода, отдельный публичный репо под исходники.
- Программы тренировок, измерение тела, графики и статистика (1ПМ и т.п.), несколько пользователей, синхронизация между устройствами сверх «каждый подход коммитится».