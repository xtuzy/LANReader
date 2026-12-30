using System.Runtime.InteropServices.JavaScript;

namespace LANReader.MauiWeb.Services;

internal static class BrowserInterop
{
    public static Uri GetBaseUri()
    {
        try
        {
            var location = JSHost.GlobalThis.GetPropertyAsJSObject("location");
            var origin = location?.GetPropertyAsString("origin");
            if (!string.IsNullOrWhiteSpace(origin) && Uri.TryCreate(origin + "/", UriKind.Absolute, out var uri))
            {
                return uri;
            }
        }
        catch
        {
            // 非浏览器环境回退到默认本地服务地址
        }

        return new Uri("http://localhost:5000/");
    }
}
