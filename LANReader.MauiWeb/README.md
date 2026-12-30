# LANReader.MauiWeb

基于 [shinyorg/mauiplatforms](https://github.com/shinyorg/mauiplatforms)（`Platform.Maui.Web`）实现的 LAN Reader 前端，直接替代原 Vue 3 项目 `lanreader.client`。

## 为什么选择 `Platform.Maui.Web` `0.4.0` + `net10.0`

当前后端 `LANReader.Server` 目标框架为 `net10.0`，因此默认配置为：
- `TargetFramework`: `net10.0`
- `Platform.Maui.Web`: `0.4.0`
- `Platform.Maui.Web.Essentials`: `0.4.0`

无需额外安装 MAUI 或 WASM workload，使用 **.NET 10 SDK** 即可直接构建发布。

> 如果你本机已安装 **.NET 11 SDK** 并希望使用最新 `0.9.1-beta`：
> 1. 将 `LANReader.MauiWeb.csproj` 中的 `<TargetFramework>net10.0</TargetFramework>` 改为 `net11.0-browser`。
> 2. 将两个 `Platform.Maui.Web*` 包版本升级为 `0.9.1-beta`。

## 集成到 `LANReader.Server`

将整个 `LANReader.MauiWeb/` 目录放到与 `LANReader.Server/` 同级的位置，然后：

### 1. 发布静态文件到 `LANReader.Server/wwwroot`

```bash
dotnet publish LANReader.MauiWeb -c Release -o LANReader.MauiWeb/publish
```

将 `LANReader.MauiWeb/publish/wwwroot` 的全部内容复制到 `LANReader.Server/wwwroot` 即可（同源托管，无需额外 CORS 配置）。

也可以在 `LANReader.Server.csproj` 中将原来的 `BuildVue` Target 替换为：

```xml
<Target Name="BuildMauiWeb" BeforeTargets="Publish">
  <Exec WorkingDirectory="..\LANReader.MauiWeb" Command="dotnet publish -c Release -o publish" />
  <RemoveDir Directories="wwwroot" Condition="Exists('wwwroot')" />
  <MakeDir Directories="wwwroot" />
  <Exec Command="robocopy &quot;..\LANReader.MauiWeb\publish\wwwroot&quot; &quot;wwwroot&quot; /E" IgnoreExitCode="true" />
</Target>
```

（若同时移除旧的 Vue 项目引用，请删除 `<ProjectReference Include="..\lanreader.client\lanreader.client.esproj">` 及 `SpaProxy` 相关属性。）

### 2. 本地前后端分离调试（可选）

如果单独执行 `dotnet run` 启动 `LANReader.MauiWeb`，由于浏览器 `fetch` 受同源策略限制，需在 `LANReader.Server/Program.cs` 中临时启用 CORS：

```csharp
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});
// ...
app.UseCors();
```

并在 `LANReader.MauiWeb/Services/BrowserInterop.cs` 中把默认回退地址或开发地址指向后端 `http://localhost:5000/`。

## 已迁移功能清单

- **首页 (`HomePage`)**：展示局域网访问地址（`/api/server-ip`）与进入书库入口
- **书库 (`LibraryPage`)**：书籍列表展示、输入路径添加书籍（`/api/books`、`/api/books/add`）
- **阅读器 (`ReaderPage`)**：
  - 顶部/底部翻页工具栏与页码输入跳转
  - 深色模式开关同步（`/api/book/{id}/page/{page}/enabledDark`）
  - PDF 页面图片浏览（翻页自动滚回顶部）
  - 添加/编辑评论（`/api/book/{id}/page/{page}/addComment/{commentId}`）
  - 目录弹层跳转（`/api/book/{id}/outlines`）
  - 评论弹层分页加载（`hasMoreBefore` / `hasMoreAfter` / `mode=-1,0,1`）及点击回填编辑
  - 页面文本弹层（`/api/book/{id}/page/{page}/text`）
- **AOT / 裁剪安全**：全项目启用 XAML 编译绑定（`x:DataType`）和 `System.Text.Json` 源生成（`AppJsonContext`）
