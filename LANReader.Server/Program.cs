using Microsoft.AspNetCore.StaticFiles;
using System.Net;
using System.Net.Sockets;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});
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
app.UseCors();
app.MapGet("/api/server-ip", () =>
{
    using var socket = new Socket(AddressFamily.InterNetwork,
        SocketType.Dgram, 0);

    socket.Connect("8.8.8.8", 65530);

    var endPoint = socket.LocalEndPoint as IPEndPoint;

    return endPoint?.Address.ToString() ?? "未知";
});
app.UseDefaultFiles();
//app.MapStaticAssets();
var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".wasm"] = "application/wasm";
contentTypeProvider.Mappings[".webcil"] = "application/octet-stream";
contentTypeProvider.Mappings[".dat"] = "application/octet-stream";
contentTypeProvider.Mappings[".blat"] = "application/octet-stream";
contentTypeProvider.Mappings[".pdb"] = "application/octet-stream";

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypeProvider
});

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthorization();

app.MapControllers();

app.MapFallbackToFile("/index.html");

app.Run();
