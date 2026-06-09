using System.Net;
using System.Net.Sockets;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddSingleton<LANReader.Server.Services.BookLibraryService>();//后添加
builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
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

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthorization();

app.MapControllers();

app.MapFallbackToFile("/index.html");

app.Run();
