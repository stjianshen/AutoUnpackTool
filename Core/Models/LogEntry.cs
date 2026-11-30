using System;

namespace AutoUnpackTool.Core.Models
{
    /// <summary>
    /// 日志条目。
    /// Owner 表示这条日志归属的文件树节点：由调用方显式传入；
    /// 未传入时由 LogHub 兜底挂到「当前活动节点」上（见 LogHub.ActivityNode），
    /// 仍取不到则为 null，代表纯系统日志（只出现在「全部日志」视图里）。
    /// </summary>
    public class LogEntry
    {
        public DateTime Timestamp { get; set; }
        public string Message { get; set; } = string.Empty;
        public ConsoleColor Color { get; set; }

        /// <summary>
        /// 界面上这一行的完整文本（时间戳 + 箭头 + 正文）。
        /// 日志行现在用只读 TextBox 呈现以支持字符级选中，复制选中文字/整行时
        /// 必须与界面所见完全一致，所以格式化只保留这一处，避免界面与剪贴板两套拼接。
        /// </summary>
        public string DisplayText => $"[{Timestamp:HH:mm:ss}]--> {Message}";

        /// <summary>归属的树节点（null=系统级日志）</summary>
        public FileItem? Owner { get; set; }
    }
}
