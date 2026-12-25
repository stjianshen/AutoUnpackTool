using System;
using System.Media;
using AutoUnpackTool.Core.Abstractions;
using AutoUnpackTool.Core.Configuration;

namespace AutoUnpackTool.Services
{
    /// <summary>
    /// 解压完成提示音。
    ///
    /// 播放放在 UI 层而不是 Core：System.Media 属于 Windows 桌面框架，而 Core 的目标框架是
    /// 跨平台的 net10.0；Core 只负责在正确时机抛完成事件（解压 + 扁平化收尾真正结束之后）。
    /// 每次调用都重新读 AppSettings，所以设置对话框保存后立即生效，不需要重启。
    /// </summary>
    public sealed class CompletionSoundService
    {
        private readonly AppSettings _settings;
        private readonly IAppLogger _logger;

        public CompletionSoundService(AppSettings settings, IAppLogger logger)
        {
            _settings = settings;
            _logger = logger;
        }

        /// <summary>
        /// 设置界面的「试听」：不看当前选中项直接响一声，
        /// 否则选「不提示」时按钮按下去毫无反馈，像是按钮坏了。
        /// </summary>
        public static void PlayPreview() => PlaySound();

        /// <summary>一个拖入的根节点（顶级压缩包 / 拖入的文件夹）解压并扁平化完成。</summary>
        public void NotifyRootCompleted(string? rootName)
        {
            if (_settings.CompletionSound != CompletionSoundMode.PerRootNode)
                return;

            PlaySound();
            _logger.Log($"[提示音] 根节点处理完成: {rootName ?? "(未知)"}", ConsoleColor.Gray);
        }

        /// <summary>整轮任务（全部根节点 + 扁平化收尾）结束。</summary>
        public void NotifyAllCompleted()
        {
            if (_settings.CompletionSound != CompletionSoundMode.Overall)
                return;

            PlaySound();
            _logger.Log("[提示音] 本轮全部任务处理完成", ConsoleColor.Gray);
        }

        /// <summary>
        /// 播系统「信息」提示音（跟随 Windows 声音方案，静音/无声卡时自然不出声）。
        /// 任何异常都不能往上抛：提示音失败不该影响解压流程。
        /// </summary>
        private static void PlaySound()
        {
            try
            {
                SystemSounds.Asterisk.Play();
            }
            catch
            {
                // 缺音频设备、系统声音服务被停用等情况直接忽略
            }
        }
    }
}
