using System.Net;
using System.Net.Sockets;
using LANReader.Server.Components;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<LANReader.Server.Services.BookLibraryService>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();

// 启用 Blazor Server（无需 WebAssembly，兼容 iPad Air 2 / iOS 15 及局域网 HTTP）
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(5000);
});

var app = builder.Build();

app.MapGet("/api/server-ip", () =>
{
    using var socket = new Socket(AddressFamily.InterNetwork,
        SocketType.Dgram, 0);

    socket.Connect("8.8.8.8", 65530);

    var endPoint = socket.LocalEndPoint as IPEndPoint;

    return endPoint?.Address.ToString() ?? "未知";
});
app.UseDefaultFiles();
app.MapStaticAssets();
app.UseStaticFiles();
app.UseAntiforgery();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthorization();

app.MapControllers();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
