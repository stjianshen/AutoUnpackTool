# 分栏拖不动、日志不能选字 & 文件列表列宽不可调 — 修复记录

## 问题描述

1. **左右分栏拖不动**：主窗口中间那条分隔条只有 5px，半屏时很难点中；
   看上去像"拉不动"，左侧文件栏还留着一大片空白。
   期望：拖拽范围不设限，能把任意一侧拖到任意比例。
2. **日志只能整条复制**：右侧日志区每行是 `ListBox` + `TextBlock`，
   行内文字选不中，只能靠「复制选中行 / 复制全部日志」按钮按整条复制；
   想把一行里的某几个字（比如一段路径）单独复制出来做不到。
3. **文件名/状态两列宽度写死**：左侧文件行的文件名 `TextBlock` 固定 `Width="300"`，
   状态列从 300 之后开始。文件栏拉宽时空白浪费在状态列右侧，拉窄时文件名被
   截断而状态列跟着顶出可视区，两列无法按需分配。

## 根本原因

- 分隔条 `GridSplitter` 只有 `Width="5"`，且没有显式 `ResizeDirection/ResizeBehavior`。
  卡片之间的视觉空隙约 16px，真正能点中的只有中间 5px，半屏时几乎抓不到，
  用户自然会认为"拉不动"。
- 日志 `ItemTemplate` 用 `TextBlock` 渲染，WPF 的 `TextBlock` 不支持文本选择；
  复制只能由 `ListBox` 选行 + 自定义复制逻辑完成。
- 文件行模板里文件名固定 `Width="300"`，状态列只是跟在后面的 `TextBlock`；
  没有共享的列宽，也没有可拖拽的列分隔条。

## 修复方案

### 1. 主分隔条：12px 抓取区 + 不限范围

- 中间列改为 `Width="Auto"`，`GridSplitter Width="12"`，
  模板只画 1px 分隔线，悬停/拖动时线加粗并换成强调色（可见的抓取反馈）。
- 显式 `ResizeDirection="Columns"`、`ResizeBehavior="PreviousAndNext"`。
- 左右两列都设 `MinWidth="0"`，拖动范围完全由鼠标决定，可以把任意一侧压到 0。
- 视觉上和两张卡片之间的空隙同宽，点空隙即可拖动。

### 2. 日志行：只读 TextBox 支持字符级选中

- `LogEntry` 增加 `DisplayText`（`[HH:mm:ss]--> 消息`），界面与复制共用一处格式化，
  避免界面文本和剪贴板文本两套拼接。
- 日志 `ItemTemplate` 从 `TextBlock` 换成只读 `TextBox`：
  - 鼠标可拖选一行里的任意字符，`Ctrl+C` 走文本框自身的复制（只复制选中的文字）；
  - 点行时通过 `GotKeyboardFocus` 反选所在 `ListBoxItem`，保留"按行复制"的旧习惯；
  - 行内右键菜单提供「复制选中文字 / 复制整行 / 复制全部日志 / 全选所有行」；
  - 行内 TextBox 会吃掉滚轮，`PreviewMouseWheel` 转发给列表自己的 `ScrollViewer`；
  - 列表 `PreviewKeyDown` 里的 `Ctrl+C` 先判断
    `Keyboard.FocusedElement is TextBox { SelectionLength: > 0 }`，有选区时放行给文本框，
    没有选区时才按行复制。`Ctrl+A` 仍保持"全选所有行"。
- 自动滚动改成只滚纵向：`ScrollIntoView` 会把超宽行的右边缘一起带进可视区，
  数据变宽后列表会被横向拖走、时间戳开头被截掉；改为直接滚列表
  `ScrollViewer.VerticalOffset = ScrollableHeight`，不碰横向偏移。

### 3. 文件名 / 处理状态列宽可拖

- 左侧 GroupBox 内容改为「表头 + TreeView」两行：
  表头是「文件名 | 分隔条 | 处理状态」，分隔条与主分隔条同样的 12px 抓取区 + 1px 线。
- `MainViewModel.FileNameColumnWidth`（默认 300）作为共享列宽：
  - 表头分隔条 `DragDelta` 时把 `FileNameColumnDefinition.Width` 同步到该属性；
  - 文件行模板的文件名 `TextBlock` 绑定
    `DataContext.FileNameColumnWidth`（`RelativeSource AncestorType=TreeView`），
    状态列自然从文件名列之后开始。
- 树是缩进结构，不同层级的缩进不同，所以列宽是"整棵树统一"的，
  表头按第一层文件行的 20px 缩进对齐；深层节点的状态列起点会再向右缩进，这是树的固有形态。

## 验证

- `dotnet build .\AutoUnpackTool.sln -c Debug`：已成功生成，0 warning / 0 error。
- 主分栏拖动（UI Automation 定位 `GridSplitter` 后注入真实鼠标拖动）：
  光标从 576 拖到 376（-200），分隔条从 570 精确移动到 370；再拖回 570，
  左右栏恢复 50/50，证明范围没有夹限。
- 表头列宽分隔条：从 365 拖到 465（+100），分隔条精确跟随；
  文件行状态文字跟着移动到"文件名列 400px"之后的位置，证明行绑定生效。
- 日志字符级选中：通过 UI Automation TextPattern 选中一行前 12 个字符，
  界面高亮显示 `[21:23:59]--`，确认只读 TextBox 的字符选择可用。
- 主窗口实跑截图确认：表头、日志行、分栏抓取区显示正常，日志仍按原颜色渲染。

## 涉及文件

- `MainWindow.xaml` / `MainWindow.xaml.cs`
- `ViewModels/MainViewModel.cs`
- `Core/Models/LogEntry.cs`
- `Services/LogListAutoScroll.cs`
- `AGENTS.md`（日志行可选中的实现约束）
