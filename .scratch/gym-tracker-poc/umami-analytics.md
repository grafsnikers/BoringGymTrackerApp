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

## Как проверить (после деплоя)

1. Push в `master` руками владельца → pages.yml деплоит.
2. Открыть https://grafsnikers.github.io/BoringGymTrackerApp/ и тапнуть пару страниц.
3. Umami Cloud → сайт → **Pages** — просмотры появляются с задержкой ~минута;
   DevTools → Network — запрос к `cloud.umami.is/api/send` со статусом 200.