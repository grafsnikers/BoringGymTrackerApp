# GymTracker (POC)

Личный трекер силовых тренировок. Blazor WebAssembly (.NET 11), mobile-first, без сервера:
данные хранятся в приватном GitHub-репозитории через REST API (см. `.scratch/gym-tracker-poc/` — карта решений).

## Запуск

```bash
cd src/GymTracker
dotnet run
```

- Локально: http://localhost:5264
- С телефона в той же Wi-Fi сети: **https://<IP-компьютера>:5265**
  (узнать IP: `ipconfig`; сервер слушает `http://0.0.0.0:5264` и `https://0.0.0.0:5265`;
  порты открой в брандмауэре при первом запросе. По http с телефона Blazor не стартует —
  рантайму нужен secure context (`crypto.subtle` доступен только на localhost/HTTPS);
  сертификат самоподписанный, браузер предупредит — «Всё равно перейти»)

## Структура

- `Pages/Record.razor` — запись тренировки (тикет 03)
- `Pages/History.razor` — список тренировок (тикет 04)
- `Pages/Exercises.razor` — история по упражнению (тикет 04)
- `Pages/Settings.razor` — ввод GitHub PAT (тикет 02)
- `Layout/NavMenu.razor` — нижняя таб-навигация

Сейчас это каркас: страницы-заглушки, тёмная mobile-first тема.