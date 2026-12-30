using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web;

namespace LANReader.MauiWeb;

public sealed class LANReaderWebApp : WebMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

public static class Program
{
    public static Task Main() => new LANReaderWebApp().RunAsync();
}
