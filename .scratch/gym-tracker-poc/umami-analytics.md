# Аналитика: Umami Cloud

Сбор веб-аналитики (просмотры, источники, страны) — Umami Cloud (hosted https://cloud.umami.is,
free tier). Privacy-first: без cookies и персональных данных.

## Что сделано (код)

- `src/GymTracker/wwwroot/index.html` — один script-тег в `<head>`:
  `<script defer src="https://cloud.umami.is/script.js" data-website-id="d17b8cd1-…">`.
- Script ID публичен by design (как GlitchTip DSN — см. [sentry-setup.md](sentry-setup.md)):
  он виден в исходниках страницы у всех.
- SPA без доп. кода: скрипт автоматически пишет pageview при клиентской навигации
  (tab-bar, ссылки `?name=`/`?date=`) — [docs.umami.is → track-single-page-apps](https://docs.umami.is/docs/guides/track-single-page-apps).
- Локальные прогоны (`dotnet run`, localhost) тоже считаются — решение владельца
  2026-12-17 («считать всё», без гашения на localhost).

## События (кастомные, `window.umami.track`)

Сервис `Services/Analytics.cs` (DI, singleton; best-effort — без скрипта Umami
no-op, в тестах и offline не бросает). Ограничение Umami: payload ≤ 120 байт —
props короткие (имена упражнений и тексты ошибок не кладём).

| Событие | Props | Где |
|---|---|---|
| `workout_created` | — | /record: первое упражнение (one-shot на сессию вкладки) |
| `workout_saved` | — | /record: первый успешный автосейв (one-shot); /history: сохранение правки |
| `save_failed` | `kind` (auth/ratelimit/network/…) | /record: catch автосейвера; /history: catch SaveAsync |
| `prefill_used` | — | /record: «+ Подход» из пустых полей (подсказка тикета 07) |
| `suggestion_used` | `origin` (catalog/history/merged), `where=edit` в /history | /record и /history (правка): тап по подсказке |
| `exercise_selected` | — | /exercises: открыто упражнение (список/ссылка ?name=) |
| `workout_opened` | — | /history: открыта карточка ?date= (не повторный apply той же даты) |
| `chart_metric_changed` | `metric` (weight/reps/volume) | ExerciseChartCard: смена Метрики |
| `chart_period_changed` | `period` (число дней или all) | ExerciseChartCard: смена Периода |
| `theme_toggled` | `theme` (dark/light) | Settings: переключатель темы |
| `token_saved` | `first` (true/false) | Settings: токен сохранён и репо проверен (one-shot + first) |
| `github_error` | `kind` | ErrorReporter.Report — те же 3 точки, что и Sentry; видит ВСЕ ошибки (в Sentry идут только reportable) |

One-shot'ы (`workout_created`, `workout_saved`) держат маркер в localStorage
(`gymtracker.analytics.session` + `имя:сессия`) — счётчики «новые тренировки за
вкладку», а не «всего за жизнь».

## Как проверить (после деплоя)

1. Push в `master` руками владельца → pages.yml деплоит.
2. Открыть https://grafsnikers.github.io/BoringGymTrackerApp/ и тапнуть пару страниц.
3. Umami Cloud → сайт → **Pages** — просмотры появляются с задержкой ~минута;
   DevTools → Network — запрос к `cloud.umami.is/api/send` со статусом 200.
4. События: Umami → сайт → **Events** — `workout_created`, `exercise_selected`
   и т.п. с props (типизация: Events, не Pages).