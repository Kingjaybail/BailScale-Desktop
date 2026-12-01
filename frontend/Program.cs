using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using RLCoach.Frontend;
using RLCoach.Frontend.Models;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient
{
    BaseAddress = new Uri("http://localhost:5080/"),
    Timeout = TimeSpan.FromMinutes(6)
});
builder.Services.AddSingleton<AiSession>();
builder.Services.AddSingleton<AppSettingsState>();

var host = builder.Build();
try
{
    var http = host.Services.GetRequiredService<HttpClient>();
    var settings = host.Services.GetRequiredService<AppSettingsState>();
    var loaded = await http.GetFromJsonAsync<AppSettingsModel>("api/settings");
    if (loaded is not null)
        settings.Replace(loaded);
}
catch
{
}

await host.RunAsync();
