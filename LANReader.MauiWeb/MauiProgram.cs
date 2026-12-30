using LANReader.MauiWeb.Services;
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web.Hosting;

namespace LANReader.MauiWeb;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiAppWeb<App>()
            .UseWebEssentials();

        var baseAddress = BrowserInterop.GetBaseUri();
        builder.Services.AddSingleton(_ => new HttpClient
        {
            BaseAddress = baseAddress
        });
        builder.Services.AddSingleton<ReaderApiClient>();

        return builder.Build();
    }
}
