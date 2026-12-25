# 解压完成提示音

## 需求

每次「解压完成 + 扁平化收尾完成」后播放提示音，并可在设置里选择三种模式：

- 不提示（默认）
- 每个拖入的根节点完成时
- 整轮全部完成时（只响一次）

## 行为定义

| 模式 | 触发时机 |
| --- | --- |
| 不提示 `None` | 永不播放 |
| 每个根节点 `PerRootNode` | 每个顶级压缩包的收尾阶段（阶段1-4）结束后响一声；每个拖入文件夹的扁平化收尾结束时也响一声 |
| 整轮完成 `Overall` | 双队列退出、并且后台扁平化收尾（顶级收尾、兜底批量、拖入文件夹）全部落地后响一声 |

- 顶级压缩包的触发点是 `ExtractionPipeline.OnTopLevelCompleted`，此时阶段1-4（清理子压缩包、清理原压缩包、批量扁平化、父目录合并）已经全部跑完，正是「解压完、扁平化完成」的时刻。
- 拖入的文件夹不进解压队列，它的完成信号来自 `DroppedFolderService.OnFinalPathResolved`（逐个文件夹收尾完成）。
- 「整轮完成」不能直接挂在监控循环退出的那一行：`FinalizeTopLevelExtractAndSmartPathAsync` 与拖入文件夹收尾都是 fire-and-forget，监控退出时它们可能还在搬目录。因此新增两个判据，等它们都归零后才响：
  - `ExtractionPipeline.HasPendingFinalization`（`_finalizingTopArchives` 非空，或智能路径收尾锁被占）
  - `DroppedFolderService.IsFinalizing`（正在跑的收尾批次数，计数器在调度时同步 +1，任务 finally 里 -1）
- 等待过程最多 10 分钟（防呆）；期间如果用户又拖入新文件 / 点了强制中止，批次号 `_completionSoundEpoch` 递增，旧等待直接作废，不会补一声迟到的提示音。
- 「整轮完成」只在**本轮真的排过任务**时才响（`_runHadWork`）：切到自动解压但队列为空时，监控循环同样会走完一遍并正常退出，没有这个标记就会在改设置后白响一声。
- 强制中止不播放「整轮完成」；解压失败（如未找到密码）走不到正规收尾，也不会触发「每个根节点」提示音。

## 配置

- `AppSettings.CompletionSound`（枚举 `CompletionSoundMode`，以数字形式写入 `settings.json`，默认 `0=None`，老配置升级后不会突然出声）。
- 界面入口：**软件设置 → 基础设置 → 解压完成提示音**，下拉框三选项 + 「试听」按钮（试听不看当前选项，选「不提示」时也能听）。
- 声音取自 Windows 的「信息 (Asterisk)」系统事件声音，跟随系统声音方案；系统静音或关掉该声音时自然无声。

## 实现位置

- `Core/Configuration/Enums.cs`：`CompletionSoundMode`。
- `Core/Configuration/AppSettings.cs`：`CompletionSound`。
- `Services/CompletionSoundService.cs`（UI 层）：门控 + 播放（`System.Media.SystemSounds.Asterisk`）。播放放在 UI 层是因为 `System.Media` 属于 Windows 桌面框架，而 Core 的目标框架是跨平台的 `net10.0`。
- `Core/Services/ExtractionPipeline.cs`：`OnAllProcessingCompleted`、`HasPendingFinalization`。
- `Core/Services/DroppedFolderService.cs`：`IsFinalizing`（收尾批次计数器）。
- `ViewModels/MainViewModel.cs`：两处上行回调 + `NotifyOverallWhenSettledAsync` 等待逻辑。
- `ViewModels/SettingsViewModel.cs`、`SettingsDialog.xaml`：配置项与试听。

## 验证

- `dotnet build .\AutoUnpackTool.sln -c Debug`：0 warning、0 error。
- 临时服务层测试工程（`obj/` 下，跑完已删除）：
  - 默认值 `None`、JSON 以数字往返 `PerRootNode` / `Overall`；
  - `CompletionSoundService` 三模式门控（模式不匹配时不响、也不写日志）；
  - `DroppedFolderService`：调度后 `IsFinalizing` 立刻为 true（无「任务尚未启动」的空窗）、收尾后归 false、`OnFinalPathResolved` 只回调一次。
- 界面探针（`obj/` 下临时 WPF 工程，跑完已删除）：直接实例化 `SettingsDialog` 截图确认新区域排版正常、下拉框按 `settings.json` 回显为「每个拖入的根节点完成时」；监听 WPF 绑定跟踪源，无任何绑定错误（`PreviewCompletionSoundCommand`、`CompletionSoundIndex` 均解析成功）。
