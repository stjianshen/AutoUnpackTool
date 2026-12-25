# 安装与构建

## 使用发布版（推荐）

1. 到 [Releases](https://github.com/stjianshen/AutoUnpackTool/releases/latest) 下载 `AutoUnpackTool-<版本>-win-x64.zip` 和 `SHA256SUMS.txt`。
2. 解压 zip 到任意目录（内含单个 `AutoUnpackTool.exe`）。
3. 单独安装 [7-Zip](https://www.7-zip.org/)（程序不附带 7z.exe）。
4. 运行 `AutoUnpackTool.exe`，在「软件设置」中选择 `7z.exe` 路径并保存。

发布包是自包含的 Windows x64 单文件程序，无需安装 .NET 运行时。需要 Windows 10 / 11 x64。

可选：校验下载资产（PowerShell）：

```powershell
Get-FileHash .\AutoUnpackTool-2.1.0-win-x64.zip -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

## 从源码构建

### 环境

- Windows 10 / 11 x64
- [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0)（本项目用 10.0.204 验证）
- 7-Zip（仅运行程序做解压时需要；构建不需要）

### 构建与运行

```powershell
git clone https://github.com/stjianshen/AutoUnpackTool.git
cd AutoUnpackTool
dotnet build .\AutoUnpackTool.sln -c Debug
dotnet run --project .\AutoUnpackTool.csproj
```

Debug 构建产物在 `bin\Debug\net10.0-windows\`。

### 发布自包含单文件

```powershell
dotnet publish .\AutoUnpackTool.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=none -p:DebugSymbols=false -o .\publish
```

也可以用根目录的 `publish.bat`（会先清空 `publish\`）。产物约 140 MB（zip 约 60 MB），
用户可以只拿到一个 exe。

## 测试

仓库没有自动化测试工程。对 `Core` 的回归验证可以在 `obj\`（已忽略）下创建临时控制台工程，
`ProjectReference` 指向 `Core\AutoUnpackTool.Core.csproj` 后跑断言，跑完删除。请勿把这类临时工程提交进仓库。

## 旧说明

旧版 README / INSTALL 曾提到 .NET 6/8、`run.bat`、`SevenZipSharp.Interop` 与模拟解压，这些早已不适用。
当前实现依赖 .NET 10 WPF，并通过外部 `7z.exe` 实际解压，详见 [README.md](README.md)。
