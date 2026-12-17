using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using GymTracker;
using GymTracker.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Ошибка-мониторинг Sentry: незапланированные .NET-исключения (в т.ч. из рендера
// Blazor) уходят в Sentry автоматически; GitHub-ошибки репортятся явно через
// ErrorReporter. Пустой DSN (SentryConfig.Dsn) = Sentry выключен, приложение
// работает как раньше — отправку включает владелец, вставив DSN в SentryConfig.
builder.UseSentry(options =>
{
    options.Dsn = SentryConfig.Dsn;
    options.Release = SentryConfig.Release;
    options.Environment = builder.HostEnvironment.Environment;
    // Персональные данные (IP, пользователь) по умолчанию не отправляем.
    options.SendDefaultPii = false;
    // Автоматический перехват исходящих HTTP-запросов отключаем: каждый 404/401
    // от GitHub API — не ошибка приложения и не должен шуметь в Sentry.
    options.DisableSentryHttpMessageHandler = true;
});

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// Хранилище токена/настроек репо (localStorage), зеркало списка тренировок
// между сессиями и единый клиент GitHub API
builder.Services.AddScoped<GitHubSettingsStore>();
builder.Services.AddScoped<ThemeStore>();
builder.Services.AddScoped<WorkoutCacheStore>();
builder.Services.AddScoped(sp => new GitHubClient(
    new HttpClient { BaseAddress = new Uri("https://api.github.com/") },
    sp.GetRequiredService<GitHubSettingsStore>(),
    sp.GetRequiredService<WorkoutCacheStore>()));
builder.Services.AddScoped<SettingsSaver>();
// Продуктовая аналитика (Umami Cloud): события через window.umami.track,
// best-effort — без скрипта аналитики no-op (unit-тесты, offline, adblock).
// ErrorReporter (статика, зовётся из GitHubClient) получает её сюда же:
// github_error уходит в Umami из той же точки, что и Sentry.
builder.Services.AddSingleton(sp => new Analytics(sp.GetRequiredService<IJSRuntime>()));
ErrorReporter.Configure(sp => sp.GetRequiredService<Analytics>());

// Контейнер строим явно: ErrorReporter (статика) резолвит из него Analytics,
// чтобы github_error уходил в Umami из той же точки, что и Sentry.
var host = builder.Build();
ErrorReporter.SetServices(host.Services);
await host.RunAsync();
