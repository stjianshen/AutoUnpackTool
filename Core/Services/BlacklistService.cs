using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AutoUnpackTool.Core.Abstractions;
using AutoUnpackTool.Core.Configuration;

namespace AutoUnpackTool.Core.Services
{
    /// <summary>
    /// 黑名单规则匹配与清理服务。
    /// 规则支持通配符（*、?）与 Perl/.NET 正则，编译结果带指纹缓存。
    /// </summary>
    public sealed class BlacklistService
    {
        // 黑名单规则编译缓存（规则未变化时复用，避免逐文件重复解析正则）
        private sealed class CompiledBlacklistRule
        {
            public string SourcePattern = string.Empty;
            public Regex? Matcher;
            public bool MatchesFullPath;
        }

        private readonly AppSettings _settings;
        private readonly IAppLogger _logger;
        private readonly FileOperationService _fileOps;

        private List<CompiledBlacklistRule> _compiledBlacklistRules = new();
        private string _compiledBlacklistSignature = string.Empty;
        private readonly object _blacklistCompileLock = new();
        private readonly HashSet<string> _reportedInvalidBlacklistPatterns = new(StringComparer.OrdinalIgnoreCase);

        public BlacklistService(AppSettings settings, IAppLogger logger, FileOperationService fileOps)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _fileOps = fileOps ?? throw new ArgumentNullException(nameof(fileOps));
        }

        /// <summary>
        /// 检查文件是否匹配黑名单规则（支持通配符与正则，规则顺序优先）
        /// </summary>
        /// <param name="filePath">文件或文件夹完整路径</param>
        /// <param name="matchedPattern">匹配到的模式（输出）</param>
        /// <returns>是否为黑名单文件</returns>
        public bool IsBlacklistedFile(string filePath, out string matchedPattern)
        {
            matchedPattern = string.Empty;

            // 跳过黑名单处理：直接返回不匹配
            if (_settings.SkipBlacklist)
                return false;

            var rules = GetCompiledBlacklistRules();
            if (rules.Count == 0)
                return false;

            string fileName = Path.GetFileName(filePath);
            string fullPath = Path.GetFullPath(filePath);

            foreach (var rule in rules)
            {
                string target = rule.MatchesFullPath ? fullPath : fileName;
                if (rule.Matcher != null && rule.Matcher.IsMatch(target))
                {
                    matchedPattern = rule.SourcePattern;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 解压产物黑名单判定：安装包解压模式下直接豁免（产物内容杂、易误删 txt 等），
        /// 其余场景等价 IsBlacklistedFile。删除动作仍统一下沉在本服务。
        /// 注意：拖入文件/文件夹扫描阶段继续调 IsBlacklistedFile，不受安装包模式影响。
        /// </summary>
        public bool IsBlacklistedExtractedArtifact(string filePath, out string matchedPattern)
        {
            matchedPattern = string.Empty;
            if (_settings.InstallerExtractMode)
                return false;
            return IsBlacklistedFile(filePath, out matchedPattern);
        }

        /// <summary>
        /// 获取黑名单规则的编译缓存。规则未变化时直接复用；
        /// 通配符预转正则、正则预编译，避免逐文件重复解析
        /// </summary>
        private List<CompiledBlacklistRule> GetCompiledBlacklistRules()
        {
            var rules = _settings.GetBlacklistRules();

            // 规则指纹：规则增删改或启用状态变化时重建缓存
            string signature = string.Join("\u0001", rules.Select(r => $"{(r.IsRegex ? "R" : "W")}\u0002{r.Pattern.Trim()}"));

            List<CompiledBlacklistRule> compiled;
            List<string> invalidWarnings = new();
            lock (_blacklistCompileLock)
            {
                if (string.Equals(signature, _compiledBlacklistSignature, StringComparison.Ordinal))
                    return _compiledBlacklistRules;

                compiled = new List<CompiledBlacklistRule>(rules.Count);
                foreach (var rule in rules)
                {
                    string pattern = rule.Pattern.Trim();
                    bool matchesFullPath = pattern.Contains('\\') || pattern.Contains('/');

                    try
                    {
                        Regex matcher;
                        if (rule.IsRegex)
                        {
                            // 正则规则：Perl/.NET 兼容语法，默认忽略大小写
                            matcher = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                        }
                        else
                        {
                            // 通配符规则：* 任意字符、? 单字符，全名匹配
                            string regexPattern = "^" + Regex.Escape(pattern)
                                .Replace("\\*", ".*")
                                .Replace("\\?", ".") + "$";
                            matcher = new Regex(regexPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                        }

                        compiled.Add(new CompiledBlacklistRule
                        {
                            SourcePattern = pattern,
                            Matcher = matcher,
                            MatchesFullPath = matchesFullPath
                        });
                    }
                    catch (ArgumentException ex)
                    {
                        // 同一无效规则只提示一次，避免扫描时刷屏
                        if (_reportedInvalidBlacklistPatterns.Add(pattern))
                        {
                            invalidWarnings.Add($"[黑名单] 无效的{(rule.IsRegex ? "正则" : "通配符")}规则已跳过: {pattern}（{ex.Message}）");
                        }
                    }
                }

                _compiledBlacklistRules = compiled;
                _compiledBlacklistSignature = signature;
            }

            // 日志可能跨线程调度，必须放在锁外，避免与 UI 线程互等
            foreach (string warning in invalidWarnings)
                _logger.Log(warning, ConsoleColor.Yellow);

            return compiled;
        }

        /// <summary>
        /// 永久删除黑名单文件（带占用重试）。收集阶段与解压产物阶段统一复用此入口。
        /// </summary>
        /// <param name="filePath">文件路径</param>
        /// <param name="matchedPattern">匹配到的模式</param>
        /// <param name="maxRetries">最大尝试次数（含首次）</param>
        /// <returns>是否删除成功（文件本来就不存在也算成功）</returns>
        public bool TryDeleteWithRetry(string filePath, string matchedPattern, int maxRetries = 3)
        {
            string fileName = Path.GetFileName(filePath);
            _logger.Log($"[黑名单] 检测到黑名单文件: {fileName} (匹配模式: {matchedPattern})", ConsoleColor.Yellow);

            // 统一走 FileOperationService 的同步带重试删除（先摘只读位，占用时 200ms 退避）
            bool ok = _fileOps.TryDelete(filePath, out string failureReason, maxRetries, 200);
            if (ok)
                _logger.Log($"[黑名单] 已永久删除: {fileName}", ConsoleColor.Green);
            else
                _logger.Log($"[黑名单] 删除失败: {fileName} - {failureReason}", ConsoleColor.Red);
            return ok;
        }

        /// <summary>
        /// 永久删除黑名单文件（兼容旧调用点，内部委托带重试删除）
        /// </summary>
        /// <param name="filePath">文件路径</param>
        /// <param name="matchedPattern">匹配到的模式</param>
        /// <returns>是否删除成功（文件本来就不存在也算成功）</returns>
        public bool DeleteBlacklistedFile(string filePath, string matchedPattern)
        {
            return TryDeleteWithRetry(filePath, matchedPattern);
        }

        /// <summary>
        /// 在智能路径扁平化之前，对解压目录递归删除黑名单匹配的文件和文件夹（含解压残留的压缩包）。
        /// 否则同级黑名单文件或文件夹会导致「恰好一个子目录且无文件」条件不满足而无法扁平化。
        /// </summary>
        public void DeleteBlacklistedFilesUnderDirectory(string rootDir)
        {
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
                return;

            // 黑名单已停用时无需扫描目录；安装包解压模式下产物树一律豁免（清理对象即解压产物）
            if (_settings.SkipBlacklist || _settings.InstallerExtractMode)
                return;

            var activeRules = _settings.GetBlacklistRules();
            if (activeRules == null || activeRules.Count == 0)
                return;

            try
            {
                _logger.Log($"[批量智能路径] 扁平化前黑名单清理: {rootDir}", ConsoleColor.Gray);

                int deletedFiles = 0, deletedDirs = 0, failedDirs = 0, failedFiles = 0;

                // 先删除黑名单文件
                foreach (string file in _fileOps.EnumerateFilesSafe(rootDir, "*.*", allDirectories: true))
                {
                    if (!File.Exists(file))
                        continue;
                    if (IsBlacklistedFile(file, out string matchedPattern))
                    {
                        if (DeleteBlacklistedFile(file, matchedPattern))
                            deletedFiles++;
                        else
                            failedFiles++;
                    }
                }

                // 再删除黑名单文件夹（从最深层次开始删除，避免父目录还有内容时无法删除）
                var allDirs = _fileOps.EnumerateDirectoriesSafe(rootDir, allDirectories: true)
                    .OrderByDescending(d => d.Length); // 从最深层次开始删除

                foreach (string dir in allDirs)
                {
                    if (!Directory.Exists(dir))
                        continue;
                    if (IsBlacklistedFile(dir, out string matchedPattern))
                    {
                        // 黑名单文件夹同样带只读子文件（命中规则的多为下载/解压产物），
                        // 必须在服务里先摘只读位再递归删，否则永远是「访问被拒绝」
                        if (_fileOps.TryDeleteDirectory(dir, out string failureReason))
                        {
                            deletedDirs++;
                            _logger.Log($"[批量智能路径] [黑名单] 已删除文件夹: {Path.GetFileName(dir)} (匹配模式: {matchedPattern})", ConsoleColor.Yellow);
                        }
                        else
                        {
                            failedDirs++;
                            _logger.Log($"[批量智能路径] [黑名单] 删除文件夹失败: {Path.GetFileName(dir)} - {failureReason}", ConsoleColor.Red);
                        }
                    }
                }

                if (deletedFiles + deletedDirs + failedFiles + failedDirs > 0)
                {
                    _logger.Log(
                        $"[批量智能路径] [黑名单] 清理完成: 删除文件 {deletedFiles} 个、文件夹 {deletedDirs} 个" +
                        (failedFiles + failedDirs > 0 ? $"，失败 {failedFiles + failedDirs} 个（原因见上方日志）" : string.Empty),
                        failedFiles + failedDirs > 0 ? ConsoleColor.Yellow : ConsoleColor.Gray);
                }
            }
            catch (Exception ex)
            {
                _logger.Log($"[批量智能路径] 扁平化前黑名单扫描失败: {ex.Message}", ConsoleColor.Yellow);
            }
        }

        /// <summary>
        /// 收集阶段按名字清理**空**黑名单文件夹（拖入文件夹扫描用）。
        ///
        /// 与 DeleteBlacklistedFilesUnderDirectory 的关键区别：这里只删空目录、绝不递归，
        /// 命中但仍有内容的文件夹原样保留。拖入的是用户自己的素材目录，目录名撞上规则
        /// （比如恰好叫「解压密码说明.txt」或「xxx推广」）时整棵删掉就是数据事故；
        /// 空目录才说明它只是解压/下载残留的空壳。
        /// 由深到浅处理：子目录先删，命中的父目录才可能变空并同样命中。
        /// </summary>
        /// <param name="rootDir">扫描根目录（只处理其子孙目录，根目录自身不参与判删）</param>
        /// <returns>实际删除的空目录数量</returns>
        public int DeleteBlacklistedEmptyDirectories(string rootDir)
        {
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
                return 0;

            // 黑名单停用时不值得白枚举一棵目录树
            if (_settings.SkipBlacklist)
                return 0;

            var activeRules = _settings.GetBlacklistRules();
            if (activeRules == null || activeRules.Count == 0)
                return 0;

            int deleted = 0, kept = 0;

            try
            {
                var allDirs = _fileOps.EnumerateDirectoriesSafe(rootDir, allDirectories: true)
                    .OrderByDescending(d => d.Length); // 从最深层次开始删，父目录才可能在子目录删完后变空

                foreach (string dir in allDirs)
                {
                    if (!Directory.Exists(dir))
                        continue; // 已被同批的上级删除牵连掉了

                    if (!IsBlacklistedFile(dir, out string matchedPattern))
                        continue;

                    // 非空即保留：名字像垃圾不代表内容是垃圾，删不删由用户自己决定
                    bool isEmpty;
                    try
                    {
                        isEmpty = Directory.GetFileSystemEntries(dir).Length == 0;
                    }
                    catch
                    {
                        continue; // 目录刚好消失或暂时不可枚举，留给下一轮
                    }

                    if (!isEmpty)
                    {
                        kept++;
                        continue;
                    }

                    if (_fileOps.TryDeleteEmptyDirectory(dir))
                    {
                        deleted++;
                        _logger.Log($"[黑名单] 已删除空文件夹: {Path.GetFileName(dir)} (匹配模式: {matchedPattern})", ConsoleColor.Yellow);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Log($"[黑名单] 清理空文件夹失败: {ex.Message}", ConsoleColor.Yellow);
            }

            if (deleted + kept > 0)
            {
                _logger.Log(
                    $"[黑名单] 空文件夹清理完成: 删除 {deleted} 个" +
                    (kept > 0 ? $"，命中但有内容、已保留 {kept} 个" : string.Empty),
                    kept > 0 ? ConsoleColor.Gray : ConsoleColor.Yellow);
            }

            return deleted;
        }

        /// <summary>
        /// 构建匹配器（供黑名单管理界面的规则校验/预览复用）
        /// </summary>
        public static Regex BuildMatcher(string pattern, bool isRegex)
        {
            if (isRegex)
            {
                return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }

            string regexPattern = "^" + Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            return new Regex(regexPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }
}

