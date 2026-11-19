# 只读文件删不掉 & 日志复制不了 — 修复记录

## 问题描述

用户拖入一个**已经解压好的文件夹**（`J:\写真\八寻真\核桃喵\...\No.044-凉月 [9P]`），日志显示黑名单命中但没有删除，看起来像"拖入解压好的文件夹不处理黑名单"：

```
[22:53:28]--> [黑名单] 检测到黑名单文件: costujun.com.url (匹配模式: ^.*(txt|url|text)$)
[22:53:28]--> [黑名单] 删除失败（不存在/权限不足/被占用）: costujun.com.url
[22:53:28]--> [黑名单] 检测到黑名单文件: 解压密码说明.txt (匹配模式: ^.*(txt|url|text)$)
[22:53:28]--> [黑名单] 删除失败（不存在/权限不足/被占用）: 解压密码说明.txt
[22:53:28]--> [智能路径] ... [批量智能路径] [DEBUG] 步骤1: 清理黑名单文件
[22:53:28]--> [黑名单] 删除失败（不存在/权限不足/被占用）: costujun.com.url   ← 第二轮又失败一次
```

第二个问题：右侧日志区是 `ListBox` + `TextBlock`，行内文本**不可选中**，Ctrl+C 拿不到任何内容，日志只能靠截图或手抄。

## 根本原因

### 1. 只读文件无法 `File.Delete`（黑名单删除失败的真因）

这批素材解压后**普遍带只读属性**（同一盘符下随手抽查即是 `ReadOnly, Archive`）：

```
J:\写真\025.晚苏susu\001.晚苏susu – 内购无水印 空姐制服 [82P／1.21GB]\0001.jpeg
Attributes=ReadOnly, Archive
```

Windows 上对只读文件调用 `File.Delete` 会抛 `UnauthorizedAccessException`（"访问被拒绝"），而旧实现是：

```csharp
// Core/Services/FileOperationService.cs（旧）
try { File.Delete(filePath); return true; }
catch (IOException) when (i < retries - 1) { Thread.Sleep(backoffMs); }
catch { return false; }        // ← UnauthorizedAccessException 直接落这里，且吞掉了原因
```

只读属性属于"权限不足"，被裸 `catch` 吞掉后日志只能写一句含糊的
`删除失败（不存在/权限不足/被占用）`，用户无从判断到底是哪种情况。

### 2. "目标本来就不存在"被当成失败

同一个 `TryDelete` 在入口还有一句 `if (!File.Exists(filePath)) return false;`。
收集阶段删掉的文件如果又被后续阶段扫到（或删除本身已成功），就会被记成"删除失败"，
日志看起来像没处理黑名单——正好放大了第一个问题。

### 3. 黑名单**文件夹**同样会被只读子文件挡住

`Directory.Delete(dir, recursive: true)` 遇到子树里的只读文件同样抛 `UnauthorizedAccessException`。

### 4. 日志不可选中

`MainWindow.xaml` 的日志 `ListBox` 没有复制通路；而 `Resources/Theme/Theme.xaml`
里自定义的 GroupBox 模板用 `TextBlock Text="{TemplateBinding Header}"` 渲染标题，
只吃字符串——想在标题旁放一个"复制日志"按钮时，整行标题会直接变成空白。

## 修复方案

### 1. `FileOperationService`：统一的"能删就删"入口

- `TryDelete(path, out failureReason)`：**先摘只读位再删**，`IOException` / `UnauthorizedAccessException`
  都按退避重试，失败时把真实异常消息回传给调用方。
- 目标已不存在 → 返回 `true`（目标达成），不再误报失败。
- `TryDeleteDirectory(path, out failureReason)`：递归摘掉子树内所有文件的只读位后再 `Directory.Delete`。
- `DeleteWithRetryAsync`（异步删除）同样在删除前摘只读位。

### 2. `BlacklistService`：日志给真实原因

```
[黑名单] 检测到黑名单文件: costujun.com.url (匹配模式: ...)
[黑名单] 已永久删除: costujun.com.url
```

失败时改成 `[黑名单] 删除失败: xxx - <真实异常消息>`；
扁平化前的目录清理增加删除/失败计数汇总，用 `TryDeleteDirectory` 处理黑名单文件夹。

### 3. 日志复制（三条通路）

- 日志标题栏右侧 **「复制日志」按钮**：复制当前视图全部日志。
- 日志列表**右键菜单**：复制选中行 / 复制当前视图全部日志 / 全选。
- **Ctrl+C** 复制选中行（没有选中行时复制全部），**Ctrl+A** 全选；
  `SelectionMode=Extended` 支持 Ctrl / Shift 多选。

复制格式与界面一致：`[HH:mm:ss]--> 消息`。剪贴板被别的进程占用时短退避重试 3 次，
仍失败才弹一次提示。

### 4. GroupBox 模板支持富标题

标题改用 `ContentPresenter`（`TextElement.FontSize/FontWeight/Foreground` 保持原来的 13px SemiBold 视觉），
字符串标题表现不变，富内容标题（文字 + 按钮）也能正常渲染。

## 验证

- 删除逻辑单元验证（临时控制台工程，直连 `AutoUnpackTool.Core`）：

```
PASS  只读文件删除
PASS  只读文件已消失
PASS  文件不存在算成功
PASS  只读目录删除
PASS  只读目录已消失
PASS  占用文件返回失败 reason=The process cannot access the file ... being used by another process.
PASS  占用文件失败有原因
ALL PASS
```

- 主窗口实跑截图：标题栏显示「信息输出 · 全部日志　复制日志」，左侧「拖拽的文件」标题样式不变。
- 通过 UI Automation 点击「复制日志」，剪贴板得到 898 字符的完整日志（`[22:59:47]--> 系统就绪...` 到
  `========== 所有处理流程完成 ==========`）。

## 涉及文件

- `Core/Services/FileOperationService.cs`
- `Core/Services/BlacklistService.cs`
- `MainWindow.xaml` / `MainWindow.xaml.cs`
- `Resources/Theme/Theme.xaml`
