# Map: GymTracker E2E

Labels: wayfinder:map

## Destination

E2E-набор GymTracker, запускаемый одной командой на машине разработчика: реальный браузер (headless Edge через Playwright) + реальное WASM-приложение (`dotnet run`), GitHub отрезан на уровне сети фикстурами в тестах. Покрыты: happy path (Настройки → запись тренировки с автосохранением → история → упражнения), ошибка проверки токена (401), сбой автосохранения с «Повторить», переключение темы. Все тесты зелёные; команда запуска и установка зависимостей задокументированы. Реализация — в отдельной сессии (тикет 01).

## Notes

- Domain: см. карту POC `.scratch/gym-tracker-poc/map.md` (модель Workout, `GitHubClient` — единственный вход в GitHub, debounce автосохранения 2 с, индикатор «ожидает / сохраняется / сохранено / ошибка»). Известный шум 404 `GymTracker.styles.css` устранён 2026-12-14 (ссылка удалена из index.html) — `errors` ожидается полностью пустым.
- Трекер: local-markdown (`.scratch/gym-tracker-e2e/`).
- Принятые решения при чартинге (2026-12-14, владелец: «все да» на все рекомендации):
  - Мок GitHub — перехват в браузере: Playwright `page.route('**api.github.com/**')`, ноль изменений в приложении; мок **stateful** (Map путей с GET/PUT-семантикой), чтобы записанное в прогоне отражалось в /history и /exercises.
  - Раннер — `@playwright/test` в `tests/e2e/` (свой package.json; `channel: 'msedge'`, браузеры не скачиваются). `.claude/skills/run-gymtracker/driver.mjs` остаётся для ручных прогонов.
  - Сервер поднимает сам прогон: playwright `webServer` (`dotnet run --project src/GymTracker`, порт 5264, reuseExistingServer, готовность по HTTP).
  - Эта карта несёт исполнение (явная инструкция владельца): итоговый тикет — реализация набора, а не решение.
- Оснастка: node (проверено v26) + установленный Edge; в Git Bash аргументы с leading slash — под `MSYS_NO_PATHCONV=1`; первая загрузка WASM медленная (до десятков секунд) — ждать только по тексту/условию, без фиксированных sleep.
- Ограничение проверки: тесты не должны обращаться к реальному github.com и не требуют токена/репо.
- Skills: grilling/domain-modeling при неясностях; run-gymtracker — для запуска приложения вручную.

## Decisions so far

(пусто — первое закрытие будет тикет 01)

## Открытые тикеты

- [E2E-набор: Playwright Test + сетевой мок GitHub API](issues/01-e2e-playwright-suite.md) — реализация набора в `tests/e2e/` (AFK task).

## Not yet specified

- Полная матрица ошибок автосохранения/чтения: rate limit (403 + Remaining=0), offline (abort сети), 409-ретрай при PUT, fallback при битом снапшоте.
- Мобильная viewport-эмуляция и PWA-аспект (manifest) как измерения e2e.
- Скриншоты/visual regression как гейт качества (сейчас — только ручные shot в driver.mjs).

## Out of scope

- CI/раннеры: запуск только локально на машине разработчика (решение владельца 2026-12-14).
- E2E против реального GitHub (токен/репо): набор никогда не трогает настоящую сеть github.com/api.github.com.