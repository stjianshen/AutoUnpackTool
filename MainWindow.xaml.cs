using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AutoUnpackTool.Core.Models;
using AutoUnpackTool.Services;
using AutoUnpackTool.ViewModels;

namespace AutoUnpackTool
{
    /// <summary>
    /// 主窗口：只保留视图层职责（XAML 加载、拖放/选中事件转投、日志自动滚动、日志复制）。
    /// 全部业务逻辑位于 MainViewModel，窗口不再持有任何服务或流程状态。
    /// </summary>
    public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
    {
        private readonly MainViewModel _vm;
        private readonly IThemeService _theme;

        public MainWindow(MainViewModel vm, IThemeService theme)
        {
            InitializeComponent();
            _vm = vm;
            _theme = theme;
            DataContext = vm;

            // 日志自动滚动由附加行为 LogListAutoScroll 负责（见 MainWindow.xaml）
            // 窗口句柄就绪后才能挂系统深浅色监听
            SourceInitialized += (_, _) => _theme.AttachWindow(this);
        }

        private void Window_DragOver(object sender, DragEventArgs e) => _vm.HandleDragOver(e);

        private void Window_Drop(object sender, DragEventArgs e) => _vm.HandleDrop(e.Data);

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            _theme.DetachWindow(this);
            _vm.Shutdown();
        }

        private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e) => _vm.OnTreeSelectionChanged(e.NewValue);

        /// <summary>
        /// 最大解压层数：选中预定义项时立即保存（等价于原 SelectionChanged）
        /// </summary>
        private void MaxDepth_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 初始化期间（Text 绑定回填导致的选择变化）不写配置
            if (!IsLoaded)
                return;

            if (CmbMaxExtractDepth.SelectedItem is ComboBoxItem item && item.Content is string content)
            {
                _vm.CommitMaxExtractDepthText(content);
            }
        }

        /// <summary>
        /// 最大解压层数：自定义输入失去焦点时保存（等价于原 LostFocus）
        /// </summary>
        private void MaxDepth_LostFocus(object sender, RoutedEventArgs e)
        {
            // 如果选中了预定义项，由 SelectionChanged 处理
            if (CmbMaxExtractDepth.SelectedItem is ComboBoxItem)
                return;

            _vm.CommitMaxExtractDepthText(CmbMaxExtractDepth.Text);
        }

        /// <summary>
        /// 文件名 / 处理状态表头的列宽分隔条：拖动过程中把宽度同步给 ViewModel，
        /// 所有文件行随拖动实时换宽（只在松手时同步会显得“拖了没反应”）。
        /// </summary>
        private void FileNameColumnSplitter_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (!FileNameColumnDefinition.Width.IsAbsolute)
                return;

            _vm.FileNameColumnWidth = FileNameColumnDefinition.Width.Value;
        }

        #region 日志复制与选中

        // 日志每一行是只读 TextBox：鼠标可以在行内拖选任意字符，Ctrl+C 只复制选中的文字。
        // 另外保留三条“按行”通路——标题栏「复制日志」按钮、列表右键菜单、Ctrl+C/Ctrl+A 快捷键
        // （没有选中文字时 Ctrl+C 仍按行复制）。选中文字的情况下必须放行给文本框自己处理。

        /// <summary>复制当前视图的全部日志（标题栏按钮 / 右键菜单）。</summary>
        private void CopyAllLogs_Click(object sender, RoutedEventArgs e) => CopyLogEntries(_vm.Logs);

        /// <summary>复制选中的日志行（右键菜单）。</summary>
        private void CopySelectedLogs_Click(object sender, RoutedEventArgs e)
        {
            var selected = LogList.SelectedItems.OfType<LogEntry>().ToList();
            if (selected.Count > 0)
                CopyLogEntries(selected);
        }

        /// <summary>全选当前视图的日志行。</summary>
        private void SelectAllLogs_Click(object sender, RoutedEventArgs e)
        {
            LogList.SelectAll();
            LogList.Focus();
        }

        private void LogList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;

            if (e.Key == Key.C)
            {
                // 行内已经有选中的文字：让只读 TextBox 走它自己的复制，不要被“按行复制”抢走
                if (Keyboard.FocusedElement is TextBox { SelectionLength: > 0 })
                    return;

                // 没有选中行时直接整段复制：光标停在日志区按 Ctrl+C 是最常见的操作
                var selected = LogList.SelectedItems.OfType<LogEntry>().ToList();
                CopyLogEntries(selected.Count > 0 ? selected : _vm.Logs);
                e.Handled = true;
            }
            else if (e.Key == Key.A)
            {
                LogList.SelectAll();
                e.Handled = true;
            }
        }

        /// <summary>
        /// 行内 TextBox 获得键盘焦点时同步选中所在行：
        /// TextBox 会吞掉鼠标按下事件，ListBoxItem 收不到点击，不补这一步“按行复制”就失灵了。
        /// </summary>
        private void LogLineTextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is not TextBox textBox)
                return;

            if (ItemsControl.ContainerFromElement(LogList, textBox) is not ListBoxItem row)
                return;

            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
                LogList.SelectedItems.Clear();

            row.IsSelected = true;
        }

        /// <summary>
        /// 行内 TextBox 自带 ScrollViewer 会把滚轮消息吃掉，日志列表因此不能滚动；
        /// 这里把滚轮转给列表自己的 ScrollViewer（不能误拿行内 TextBox 的滚动条）。
        /// </summary>
        private void LogLineTextBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (FindOwnScrollViewer(LogList) is not ScrollViewer scrollViewer)
                return;

            scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta / 120.0 * 48);
            e.Handled = true;
        }

        /// <summary>只读文本框行内右键：复制选中的文字（没选中就复制整行）。</summary>
        private void CopySelectedLogText_Click(object sender, RoutedEventArgs e)
        {
            if (!TryGetContextTextBox(sender, out var textBox))
                return;

            CopyTextToClipboard(textBox.SelectionLength > 0 ? textBox.SelectedText : textBox.Text);
        }

        /// <summary>只读文本框行内右键：复制这一整行（含时间戳前缀）。</summary>
        private void CopyLogLine_Click(object sender, RoutedEventArgs e)
        {
            if (TryGetContextTextBox(sender, out var textBox))
                CopyTextToClipboard(textBox.Text);
        }

        /// <summary>从右键菜单项回查触发它的日志行文本框。</summary>
        private static bool TryGetContextTextBox(object sender, out TextBox textBox)
        {
            textBox = null!;
            if (sender is not MenuItem item)
                return false;

            if (ItemsControl.ItemsControlFromItemContainer(item) is not ContextMenu menu)
                return false;

            if (menu.PlacementTarget is not TextBox target)
                return false;

            textBox = target;
            return true;
        }

        /// <summary>右键按下时就选中该行（WPF 默认右键不改选中，菜单会对着别的行操作）。</summary>
        private void LogList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(LogList, (DependencyObject)e.OriginalSource) is not ListBoxItem row)
                return;

            if (row.IsSelected)
                return;

            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
                LogList.SelectedItems.Clear();

            row.IsSelected = true;
        }

        /// <summary>把日志条目拼成与界面一致的文本后写入剪贴板。</summary>
        private void CopyLogEntries(IEnumerable<LogEntry> entries)
        {
            var builder = new StringBuilder();
            foreach (var entry in entries)
                builder.AppendLine(entry.DisplayText);

            CopyTextToClipboard(builder.ToString());
        }

        /// <summary>复制任意文本（行内选中文字 / 整行 / 整段日志共用）。</summary>
        private void CopyTextToClipboard(string text)
        {
            if (string.IsNullOrEmpty(text))
                return;

            if (!TrySetClipboardText(text))
            {
                MessageBox.Show(
                    "复制日志到剪贴板失败：剪贴板被其他程序占用，请稍后再试。",
                    "复制日志",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        /// <summary>找控件自己的 ScrollViewer，跳过 ListBoxItem 内部（日志行 TextBox 也带一个）。</summary>
        private static ScrollViewer? FindOwnScrollViewer(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ListBoxItem)
                    continue;

                if (child is ScrollViewer scrollViewer)
                    return scrollViewer;

                var found = FindOwnScrollViewer(child);
                if (found is not null)
                    return found;
            }

            return null;
        }

        /// <summary>剪贴板偶发被其他进程占用（CLIPBRD_E_CANT_OPEN），短退避重试几次。</summary>
        private static bool TrySetClipboardText(string text)
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch (COMException)
                {
                    Thread.Sleep(50);
                }
                catch
                {
                    return false;
                }
            }

            return false;
        }

        #endregion
    }
}
