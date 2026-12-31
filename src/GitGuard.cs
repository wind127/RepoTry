using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace RepoTry
{
    // Never search a working copy or the current PATH for an executable.
    internal static class GitGuard
    {
        static readonly string Git = Locate();
        static string Locate()
        {
            try
            {
                string root = null;
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\GitForWindows"))
                    if (key != null) root = key.GetValue("InstallPath") as string;
                if (String.IsNullOrWhiteSpace(root))
                    root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git");
                string exe = Path.Combine(root, "cmd", "git.exe");
                if (!File.Exists(exe) || !Path.IsPathRooted(exe) || exe.StartsWith(@"\\"))
                    return null;
                var version = FileVersionInfo.GetVersionInfo(exe);
                if (version.FileMajorPart < 2 || (version.FileMajorPart == 2 && version.FileMinorPart < 43))
                    return null;
                return exe;
            }
            catch { return null; }
        }

        static int Probe(string repo, string arguments, string input, out string output)
        {
            output = null;
            var info = new ProcessStartInfo(Git,
                "--no-optional-locks --git-dir=.git --work-tree=. " +
                "-c core.fsmonitor=false -c core.untrackedCache=false -c core.hooksPath=NUL " +
                "-c protocol.allow=never " + arguments);
            info.WorkingDirectory = repo;
            info.UseShellExecute = false;
            info.RedirectStandardError = info.RedirectStandardOutput = true;
            info.RedirectStandardInput = true;
            info.CreateNoWindow = true;
            // Local-only Git plumbing. Suppress inherited repository, helper and trace settings.
            var env = info.EnvironmentVariables;
            foreach (var name in new System.Collections.ArrayList(env.Keys))
                if (((string)name).StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)) env.Remove((string)name);
            env["GIT_CONFIG_NOSYSTEM"] = "1";
            env["GIT_CONFIG_GLOBAL"] = "NUL";
            env["GIT_TERMINAL_PROMPT"] = "0";
            env["GIT_NO_LAZY_FETCH"] = "1";
            env["GIT_NO_REPLACE_OBJECTS"] = "1";
            using (var child = Process.Start(info))
            {
                var stdout = child.StandardOutput.BaseStream;
                var errors = child.StandardError.ReadToEndAsync();
                var result = Task.Run(() => ReadNames(stdout));
                var write = Task.Run(() => {
                    using (var stream = child.StandardInput.BaseStream)
                    {
                        if (input == null) return;
                        byte[] bytes = Encoding.UTF8.GetBytes(input);
                        stream.Write(bytes, 0, bytes.Length);
                    }
                });
                if (!child.WaitForExit(8000))
                {
                    try { child.Kill(); } catch { }
                    return -1;
                }
                if (!Task.WaitAll(new Task[] { write, result, errors }, 2000)) return -1;
                output = result.Result;
                return errors.Result.Length > 0 ? -1 : child.ExitCode;
            }
        }

        static string ReadNames(Stream source)
        {
            var buffer = new byte[8192];
            using (var data = new MemoryStream())
            {
                int n;
                while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (data.Length + n > 32 * 1024 * 1024)
                        throw new IOException("Git 列表超出上限");
                    data.Write(buffer, 0, n);
                }
                return new UTF8Encoding(false, true).GetString(data.GetBuffer(), 0, (int)data.Length);
            }
        }

        // Batch the initial scan by repository. Recheck uses a fresh index and HEAD.
        internal static void CheckMany(string repo, List<Artifact> items)
        {
            if (items.Count == 0) return;
            try { Inspect(repo, items); }
            catch { Hold(items, "无法核实 Git 状态"); }
        }

        static void Hold(List<Artifact> items, string reason)
        {
            foreach (var item in items) item.Block = item.Block ?? reason;
        }

        static void Inspect(string repo, List<Artifact> items)
        {
            if (Git == null) { Hold(items, "需要 Git for Windows 2.43+"); return; }
            repo = Path.GetFullPath(repo).TrimEnd(Path.DirectorySeparatorChar);
            string metadata = Path.Combine(repo, ".git");
            if (!Directory.Exists(metadata) || (File.GetAttributes(metadata) & FileAttributes.ReparsePoint) != 0)
            {
                Hold(items, "工作树或共享 Git 目录");
                return;
            }
            var cfg = new FileInfo(Path.Combine(metadata, "config"));
            if (!cfg.Exists || cfg.Length > 256 * 1024 || (cfg.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException();
            foreach (var line in File.ReadLines(cfg.FullName))
            {
                string option = line.Trim().ToLowerInvariant();
                if (option.StartsWith("[include") || option.StartsWith("[extensions") ||
                    option.StartsWith("worktree") || option.StartsWith("fsmonitor") ||
                    option.StartsWith("excludesfile") || option.StartsWith("hookspath") ||
                    option.EndsWith("\\", StringComparison.Ordinal))
                {
                    Hold(items, "特殊 Git 配置，需人工核对");
                    return;
                }
            }
            var targets = new Dictionary<string, Artifact>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                string path = Path.GetFullPath(item.Path);
                if (!path.StartsWith(repo + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new IOException();
                string key = path.Substring(repo.Length + 1).Replace('\\', '/');
                if (key.Contains(":") || key.StartsWith("!", StringComparison.Ordinal)) throw new IOException();
                targets.Add(key, item);
            }
            string names;
            if (Probe(repo, "ls-files --cached -z", null, out names) != 0) throw new IOException();
            ProtectTracked(repo, targets, names, "含 Git 跟踪文件", "上级仓库的 Git 索引中有记录");
            int head = Probe(repo, "rev-parse --verify --quiet HEAD", null, out names);
            if (head == 0)
            {
                if (Probe(repo, "ls-tree -rz --name-only HEAD", null, out names) != 0) throw new IOException();
                ProtectTracked(repo, targets, names, "当前提交中有记录", "上级仓库的当前提交中有记录");
            }
            else if (head != 1) throw new IOException();
            // Only the owning repository decides whether a directory is ignored.
            // Enclosing repositories can still track files in a nested checkout.
            var local = targets.Where(pair => String.Equals(pair.Value.Repo, repo, StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Key).ToArray();
            if (local.Length == 0) return;
            // Some Framework hosts emit a BOM when StandardInput is initialized.
            // Put a non-candidate first so its encoding cannot hide the first real path.
            string queries = ".gitignore\0" + String.Join("\0", local) + "\0";
            int code = Probe(repo, "check-ignore -z --stdin", queries, out names);
            if (code != 0 && code != 1) throw new IOException();
            var ignored = new HashSet<string>(names.Split('\0'), StringComparer.Ordinal);
            foreach (var key in local)
                if (!ignored.Contains(key)) targets[key].Block = targets[key].Block ?? "目录未被 Git 忽略";
        }

        static void ProtectTracked(string repo, Dictionary<string, Artifact> targets, string names,
            string reason, string parentReason)
        {
            foreach (var name in names.Split('\0'))
            {
                string key = name;
                while (key.Length > 0)
                {
                    Artifact item;
                    if (targets.TryGetValue(key, out item))
                    {
                        if (item.Allowed)
                            item.Block = String.Equals(item.Repo, repo, StringComparison.OrdinalIgnoreCase) ? reason : parentReason;
                        break;
                    }
                    int sep = key.LastIndexOf('/');
                    if (sep < 0) break;
                    key = key.Substring(0, sep);
                }
            }
        }
    }
}
