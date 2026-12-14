using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using GymTracker;
using GymTracker.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// Хранилище токена/настроек репо (localStorage) и единый клиент GitHub API
builder.Services.AddScoped<GitHubSettingsStore>();
builder.Services.AddScoped<ThemeStore>();
builder.Services.AddScoped(sp => new GitHubClient(
    new HttpClient { BaseAddress = new Uri("https://api.github.com/") },
    sp.GetRequiredService<GitHubSettingsStore>()));
builder.Services.AddScoped<SettingsSaver>();

await builder.Build().RunAsync();
