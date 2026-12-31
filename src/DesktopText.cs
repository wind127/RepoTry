using System;
using System.Collections.Generic;

namespace RepoTry
{
    // Translate only at the desktop boundary. The scanner and CLI report keep their original values.
    internal static class DesktopText
    {
        internal static bool UseEnglish(string preference, string windowsLanguage)
        {
            if (String.Equals(preference, "en", StringComparison.OrdinalIgnoreCase)) return true;
            if (String.Equals(preference, "zh", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(preference, "zh-CN", StringComparison.OrdinalIgnoreCase)) return false;
            return !String.Equals(windowsLanguage, "zh", StringComparison.OrdinalIgnoreCase);
        }

        static readonly Dictionary<string, string> Reasons = new Dictionary<string, string> {
            { "已设置 .repotrykeep 保留标记", ".repotrykeep marker" },
            { "目录信息不完整，无法确认内容", "Incomplete folder scan" },
            { "没有可复核的扫描记录", "No scan record to verify" },
            { "目录已移动、不可访问或项目依据已变化", "Folder moved, access failed or project markers changed" },
            { "目录内容已变化，请重新扫描", "Folder changed. Scan again." },
            { "可能包含打包或发布成果", "Possible release package" },
            { "可能包含可交付程序", "Possible deliverable" },
            { "缺少同级 package.json 或依赖锁文件", "Missing package.json or lockfile" },
            { "虚拟环境可能含未记录依赖", "Possibly unrecorded dependencies" },
            { "可能包含发布成果或构建脚本", "Possible release or build script" },
            { "含敏感文件或需保留的数据", "Sensitive or retained data" },
            { "依赖目录顶层含未识别文件", "Unknown top-level dependency file" },
            { "字节码目录中存在其他文件", "Non-bytecode files" },
            { "存在未识别的文件或可交付成果", "Unknown files or deliverables" },
            { "另有部分目录未读取", "Additional folders were not scanned." },
            { "请选择本地固定盘上的项目文件夹，不支持整盘、回收站、链接或 Git 元数据路径",
              "Select a folder on a local fixed drive. Drive roots, the Recycle Bin, links and Git metadata are excluded." },
            { "链接或离线目录，未读取", "Link or offline folder skipped" },
            { "包含回收站目录", "Contains a Recycle Bin folder" },
            { "含嵌套仓库，已跳过其元数据", "Nested Git metadata skipped" },
            { "存在链接、离线文件或异常路径", "Link, offline file or unsafe path" },
            { "含私有配置或发布目录", "Private config or release folder" },
            { "存在硬链接，无法判断共享范围", "Hard link with unknown scope" },
            { "Git 列表超出上限", "Git list limit exceeded" },
            { "无法核实 Git 状态", "Git status unavailable" },
            { "需要 Git for Windows 2.43+", "Requires Git for Windows 2.43+" },
            { "工作树或共享 Git 目录", "Worktree or shared Git folder" },
            { "特殊 Git 配置，需人工核对", "Review custom Git settings" },
            { "含 Git 跟踪文件", "Tracked in Git index" },
            { "当前提交中有记录", "Tracked in HEAD" },
            { "上级仓库的 Git 索引中有记录", "Tracked in a parent repository's Git index" },
            { "上级仓库的当前提交中有记录", "Tracked in a parent repository's HEAD" },
            { "目录未被 Git 忽略", "Git does not ignore this folder" },
            { "未选择或受保护", "Skipped: unselected or protected" },
            { "系统回收站操作需要 STA 线程。", "The Recycle Bin requires an STA thread." },
            { "系统不支持所需的回收站操作。", "This system does not support the required Recycle Bin operation." },
            { "系统解析出的目录与所选目录不一致。", "Windows resolved a different folder than the one selected." },
            { "不能确认此目录可安全放入回收站，已取消操作。", "Canceled because a safe move to the Recycle Bin could not be verified." },
            { "未确认目录已移入回收站，请检查原目录和回收站。", "Move unconfirmed. Check the original folder and the Recycle Bin." },
            { "仅支持本地磁盘上规范的非根目录路径。", "Select a valid local folder below the drive root." },
            { "仅支持本地固定磁盘上的目录。", "Only folders on local fixed drives are supported." },
            { "目录路径包含受保护或无效的名称。", "The path contains a protected or invalid name." },
            { "目录或其父路径是链接、重解析点或已发生变化。", "The folder or a parent is a link, a reparse point or has changed." },
            { "系统未确认回收站操作成功。", "Windows did not confirm the move to the Recycle Bin." }
        };

        // Match only known prefixes so filenames in a warning remain unmodified.
        static readonly Dictionary<string, string> WarningPrefixes = new Dictionary<string, string> {
            { "跳过异常名称，所在目录 ", "Skipped an unsafe name under " },
            { "跳过链接或离线目录 ", "Skipped link or offline folder " },
            { "目录不可访问或存在不安全路径 ", "Inaccessible folder or unsafe path " }
        };
        internal static string EnglishReason(string message)
        {
            const string failed = "复核未通过 · ";
            if (message.StartsWith(failed, StringComparison.Ordinal))
                return "Skipped after recheck · " + EnglishReason(message.Substring(failed.Length));
            string translated;
            if (Reasons.TryGetValue(message, out translated)) return translated;
            foreach (var pair in WarningPrefixes)
                if (message.StartsWith(pair.Key, StringComparison.Ordinal))
                    return pair.Value + message.Substring(pair.Key.Length);
            return message;
        }
    }
}
