# AGENTS.md — 给 AI 代理的项目约定

本文件是这个仓库的硬性工作约定。改动代码前先读它；与它冲突的个人习惯以本文件为准。

## 项目速览

- **AutoUnpackTool**：C# WPF 桌面工具（`net10.0-windows`），自动测试压缩包密码并递归解压。
- **`Core/`** 是独立的类库 `AutoUnpackTool.Core`（服务、模型、配置），UI 层在仓库根目录
  （`MainWindow.xaml`、`ViewModels/`、`Services/`、`Resources/Theme/Theme.xaml`）。
- 解压引擎是外部 `7z.exe`，路径由 `AppSettings` 配置；配置存 `%APPDATA%\AutoUnpackTool\settings.json`。
- 注释一律中文，写「为什么」而不是复述代码；日志统一走 `IAppLogger`。

## 构建：每次改完必须构建（硬性要求）

**任何代码改动完成后都必须构建，并在回复里给出构建结果。** 不允许只说"改好了"而不跑构建。

```powershell
dotnet build .\AutoUnpackTool.sln -c Debug
```

- 必须看到 `已成功生成`，且**零 error、零 warning**；有 warning 要么修掉，要么在回复里解释为什么可以留。
- XAML 改动同样要构建（XAML 编译错误、`Click=`/`PreviewKeyDown=` 等事件处理器名写错，只有构建才会暴露）。
- 只改 `.md` 文档可以不构建。

### `bin\Debug` 被正在运行的程序占用时

用着这个工具时会开着 `AutoUnpackTool.exe`，它会锁住 `bin\Debug\net10.0-windows\*.dll`，
此时 `dotnet build` 会报 `MSB3027 / MSB3021 文件被 AutoUnpackTool (PID) 锁定`。
**这不是编译失败，但也不能当成构建完成**，按下面处理：

1. 先构建到暂存目录，确认编译本身是通的：

   ```powershell
   dotnet build .\AutoUnpackTool.csproj -c Debug -o .\obj\verify-build
   ```

2. 在回复里明确说明：编译已验证，但 `bin\Debug` 里的产物仍是旧版本，**必须关掉运行中的实例后才能生成**。
3. 需要动正在运行的实例（结束进程 / 重启）时，先问用户——他可能正在解压或持有一次性密码。
   用户同意后再：

   ```powershell
   Get-Process AutoUnpackTool -ErrorAction SilentlyContinue | Stop-Process
   dotnet build .\AutoUnpackTool.sln -c Debug
   ```

4. 构建通过后可以顺手启动新版本：`Start-Process .\bin\Debug\net10.0-windows\AutoUnpackTool.exe`。

## 运行 / 验证

- 没有单元测试工程。核心服务（删除重试、黑名单、智能路径等）要验证时，在 `obj\`（已被 .gitignore 忽略）
  下建临时控制台工程 `ProjectReference` 到 `Core\AutoUnpackTool.Core.csproj` 跑断言，跑完删掉。
- UI 改动要实跑看效果：启动 `.\obj\verify-build\AutoUnpackTool.exe` 后截图窗口确认，
  不要只凭 XAML 想象布局（例如 GroupBox 自定义模板只吃字符串标题，富内容标题会整行空白）。
- 验证用的临时文件放 `obj\`，不要污染仓库根目录。

## 提交

- 遵循仓库现有风格：Conventional Commits + 中文正文（`fix(blacklist): ...`、`perf(path): ...`）。
- 一个逻辑改动一个提交；提交前 `git status` 确认没有夹带 `obj/`、`bin/`、截图等临时文件。
- 修复类改动同时写一份 `BUGFIX_*.md` 记录（现象 / 根因 / 修复 / 验证），与仓库现有文档保持一致。

## 容易踩的坑

- **只读文件删不掉**：解压产物普遍带 `ReadOnly`，`File.Delete` 会抛 `UnauthorizedAccessException`；
  删除统一走 `FileOperationService.TryDelete` / `TryDeleteDirectory`（内部会先摘只读位）。
- **日志区可选但别抢键盘**：日志是 `ListBox` + 每行只读 `TextBox`（行内可拖选字符）。
  列表 `PreviewKeyDown` 的 `Ctrl+C` 必须先判断 `Keyboard.FocusedElement is TextBox { SelectionLength: > 0 }` 并放行，
  否则行内选中的文字会被「按行复制」吞掉；行内 `TextBox` 会吃掉滚轮，已由
  `LogLineTextBox_PreviewMouseWheel` 转给列表自己的 `ScrollViewer`。
  行文本统一用 `LogEntry.DisplayText`，界面和剪贴板不要再各拼一套。
- **分栏 / 列宽都走 GridSplitter**：主分栏是 12px 抓取区（中间列 `Width=Auto`，左右列 `MinWidth=0`）；
  文件名/状态列宽由表头分隔条写 `MainViewModel.FileNameColumnWidth`，文件行模板绑定它，
  别再在 `HierarchicalDataTemplate` 里写死 `Width="300"`。日志自动滚动只调纵向偏移，
  `ScrollIntoView` 会把超宽行的右边缘一起横向带进视口。
- **自定义 GroupBox 模板**：`Resources/Theme/Theme.xaml` 里标题用 `ContentPresenter`，别改回 `TextBlock Text=`。
- **长任务阻塞 UI**：耗时操作放后台线程，UI 更新走既有 `InvokeOnUi` / `LogHub` 封装。
