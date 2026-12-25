# AutoUnpackTool

AutoUnpackTool 是一个面向 Windows 10 / 11（x64）的自动解压桌面工具：把压缩包或文件夹拖进窗口，它会识别压缩格式、自动测试密码、递归解压嵌套压缩包，并在收尾阶段把多余的多层目录整理成最终产物。使用 C#、WPF 与 .NET 10 编写。

## 功能

- **拖入即处理**：支持一次拖入多个压缩文件或文件夹，提供自动解压 / 手动解压两种模式。
- **密码测试**：先尝试无密码，再测试一次性密码与永久密码（按使用次数与最近使用时间排序）；密码可在「编辑密码」中维护，也可在设置里指定每行一个密码的 TXT 密码本。快速密码测试先用 `7z l -slt` 探测加密标志，未加密的包免去全量校验。
- **递归与分卷**：解压产物中的压缩包会继续识别并递归处理（最大层数可设，0 = 不限制）；识别 `.7z.001`、`.part1.rar`、`.zip.001`、`.z01`、`.r00` 等分卷组；可自动清理 `xxx.rar删1` 这类被加料的后缀。
- **智能路径整理**：多层嵌套且「只有一个子目录、没有其它内容」时，把深层内容提升到顶层并清理空目录。目录名支持「拼接」与「智能选择」（偏好更长、含中日韩文字的目录名）；输出产物重名时可选跳过 / 覆盖 / 重命名。
- **黑名单**：用通配符或正则规则匹配文件，命中项会被**永久删除（不进回收站）**；命中的空目录也会被清理，但有内容的目录不会递归删除。主界面可一键停用。
- **隐写载体探测**：默认开启，使用 7-Zip `-t#` 扫描 MP4/MKV 等视频容器里内嵌的压缩包，优先按区间裁出真实压缩包。
- **安装包解压模式**：保留产物目录结构，跳过产物黑名单删除与智能路径扁平化，只识别分卷 / 隐写产物。
- **界面**：WPF-UI Fluent 界面与主题（跟随系统 / 浅色 / 深色）；可拖动的主分栏与文件名列宽；日志按选中节点过滤，支持行内选字、按行复制与复制整个视图；解压完成提示音（默认不提示）。

## 下载与安装

从 [GitHub Releases](https://github.com/stjianshen/AutoUnpackTool/releases/latest) 下载最新版本 **2.1.0**：

- `AutoUnpackTool-2.1.0-win-x64.zip`：自包含的 Windows x64 单文件程序（内含 .NET 运行时，无需另装 .NET）
- `SHA256SUMS.txt`：上述资产的 SHA-256 校验和（格式为 `<hash>  <文件名>`）

解压 zip 到任意目录，双击 `AutoUnpackTool.exe` 即可。首次使用需要在「软件设置」里指定 `7z.exe` 路径——**7-Zip 是必需的外部依赖，本仓库与发行包都不附带 7-Zip**，请到 [7-Zip 官网](https://www.7-zip.org/) 安装（通常为 `C:\Program Files\7-Zip\7z.exe`）。

系统要求：Windows 10 / 11 x64。

## 使用

1. 打开「软件设置」，选择 `7z.exe` 并点「保存配置」；
2. 在顶部选择输出目录，并选择「自动解压」或「手动解压」；
3. 把压缩文件或文件夹拖进窗口（窗口打开后可继续拖入）；
4. 按界面提示点击主按钮，右侧查看日志、状态与最终路径。

更完整的说明见 [USAGE.md](USAGE.md)。

## 从源码构建

需要 Windows 与 .NET SDK 10（本版本使用 10.0.204 构建）。

```powershell
git clone https://github.com/stjianshen/AutoUnpackTool.git
cd AutoUnpackTool
dotnet build .\AutoUnpackTool.sln -c Debug
dotnet run --project .\AutoUnpackTool.csproj
```

发布自包含单文件版本（与 Releases 里的资产相同的构建参数）：

```powershell
dotnet publish .\AutoUnpackTool.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=none -p:DebugSymbols=false -o .\publish
```

仓库目前没有自动化测试工程；`Core` 的关键行为用临时控制台断言工程验证（放在已忽略的 `obj/` 下，不提交）。构建与验证记录见 [CHANGELOG.md](CHANGELOG.md)。

## 项目结构

| 路径 | 说明 |
| --- | --- |
| `Core/` | 与界面无关的类库 `AutoUnpackTool.Core`：配置、解压管线、密码、路径整理、黑名单、隐写探测等 |
| `ViewModels/` | MVVM 视图模型（主窗口、设置、密码本、黑名单） |
| `Services/` | UI 层服务（日志、主题、对话框、剪贴板、完成提示音） |
| `*.xaml` / `*.xaml.cs` | 主窗口与各对话框 |
| `Resources/Theme/Theme.xaml` | 主题资源 |
| `publish.bat` | 本机发布自包含单文件版本的脚本 |

## 配置、隐私与数据

- 配置文件：`%APPDATA%\AutoUnpackTool\settings.json`（解压相关设置、黑名单规则、永久密码都以 JSON 保存）。
- **永久密码以明文保存在该 JSON 中**；一次性密码只保存在内存中，退出后清除。请勿把配置文件分享给他人。
- 程序不发起网络请求、不包含遥测；只会启动你在设置里指定的 `7z.exe` 做本地解压 / 探测。
- 黑名单命中项会被永久删除（不经回收站），默认规则列表为空；使用前请确认规则范围。

## 已知限制

- 仅支持 Windows（WPF），发布包只提供 win-x64。
- 没有 7-Zip（`7z.exe`）无法解压；各种压缩格式能否处理取决于所装 7-Zip 版本。
- 仅提供便携 zip，不含安装程序。
- 发布 exe 未做 Authenticode 代码签名，首次运行时 Windows SmartScreen 可能提示；请用 `SHA256SUMS.txt` 核对下载文件的 SHA-256。
- 隐写探测基于 7-Zip 的 `-t#` 哈希扫描，较耗时且属于启发式，可能漏检。

## 许可

本项目采用 [MIT License](LICENSE)。第三方依赖及其许可信息见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

问题反馈：<https://github.com/stjianshen/AutoUnpackTool/issues>
