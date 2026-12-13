# Scaffold: Blazor WASM проект GymTracker

Labels: wayfinder:task
Type: task
Status: resolved
AFK: да

## Question

Подготовить базовый проект, чтобы все дальнейшие решения проверялись на живом приложении:
- `dotnet new blazorwasm` (.NET 11) в папке `src/GymTracker/` текущего репо;
- мобильный каркас (нижняя навигация или таб-бар, viewport meta), тёмная/светлая тема — минимально;
- локальный запуск (`dotnet run`) и доступ с телефона по IP в той же сети — зафиксировать в README;
- проект собирается и открывается в браузере.

## Answer

Выполнено (AFK, 2026-12-13):

- Создан проект `src/GymTracker` (`dotnet new blazorwasm`, net11.0, SDK 11.0.101), сборка чистая (0 warnings, 0 errors).
- Удалён десктопный шаблонный каркас (sidebar, Counter/Weather); сделан mobile-first: нижняя таб-навигация (Запись / История / Упражнения / Настройки), тёмная тема, `max-width: 640px`, `env(safe-area-inset-bottom)`.
- Страницы-заглушки: `/record`, `/history`, `/exercises`, `/settings` — все отдают 200, проверено curl + `dotnet run`.
- Запуск: `dotnet run` в `src/GymTracker` → http://localhost:5264; с телефона — `http://<IP>:5264` (сервер запущен с `--urls http://0.0.0.0:5264`; IP машины на момент проверки — 192.168.0.193). Инструкции в `src/GymTracker/README.md`.