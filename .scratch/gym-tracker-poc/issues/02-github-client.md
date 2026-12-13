# GitHubClient: чтение и запись тренировок через API

Labels: wayfinder:task
Type: task
Status: open
Blocked by: 01
AFK: да

## Question

Реализовать клиент GitHub API поверх решений из research-github-as-db.md:
- fine-grained PAT: ввод на экране настроек, хранение в localStorage, заголовок `Authorization: Bearer`;
- чтение: список файлов каталога `data/` + GET содержимого тренировки (Contents API, base64 → JSON);
- запись: PUT `data/<date>-<slug>.json` (message + content + sha при обновлении) — каждый подход автосохраняется этим запросом; при конфликте sha — повторить с новым base;
- инициализация: пустой приватный репо создать через первый Contents PUT (Git Data API на пустом repo даёт 409);
- базовые ошибки: нет токена, 401/403, rate limit — понятное сообщение в UI;
- данные (URL приватного репо, branch) — в конфигурации приложения.

## Answer

(заполняется при резолве)