using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace RepoTry
{
    // Discovery never runs build tools, package managers or a repository's own code.
    internal static class Engine
    {
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        const string Keep = ".repotrykeep";
        const string Protected = "已设置 .repotrykeep 保留标记";
        const string Uncertain = "目录信息不完整，无法确认内容";

        public static ScanReport Scan(string root, CancellationToken cancellation, Action<string> progress)
        {
            return new Walker(cancellation, progress, null).Run(root);
        }

        public static bool Recheck(Artifact original, out string reason)
        {
            reason = "没有可复核的扫描记录";
            if (original == null || !original.Allowed || String.IsNullOrEmpty(original.Signature) ||
                String.IsNullOrEmpty(original.Root) || String.IsNullOrEmpty(original.Path)) return false;

            // Rebuild the project context on the route to this specific candidate.
            // A new enclosing repository or artifact must not inherit an earlier selection.
            var report = new Walker(CancellationToken.None, null, original.Path).Run(original.Root);
            reason = "目录已移动、不可访问或项目依据已变化";
            if (report.Items.Count != 1) return false;
            Artifact fresh = report.Items[0];
            if (original.Path != fresh.Path || original.Root != fresh.Root || original.Repo != fresh.Repo ||
                original.Kind != fresh.Kind) return false;
            if (!fresh.Allowed) { reason = fresh.Block; return false; }
            if (original.Signature != fresh.Signature || original.Bytes != fresh.Bytes ||
                original.Files != fresh.Files || original.LastUtc != fresh.LastUtc)
            {
                reason = "目录内容已变化，请重新扫描";
                return false;
            }
            reason = null;
            return true;
        }

        // Reject DOS device names, alternate streams and ambiguous Win32 aliases.
        static bool PlainName(string name)
        {
            if (name.Length == 0 || name.EndsWith(".", StringComparison.Ordinal) ||
                name.EndsWith(" ", StringComparison.Ordinal) || name.IndexOf(':') >= 0) return false;
            string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            return stem != "NUL" && stem != "CON" && stem != "AUX" && stem != "PRN" &&
                !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && Char.IsDigit(stem[3]));
        }

        static bool UnsafeAttributes(FileAttributes flags)
        {
            // Include cloud placeholders that would recall content when opened.
            return (flags & (FileAttributes.ReparsePoint | FileAttributes.Offline |
                FileAttributes.Device | (FileAttributes)0x440000)) != 0;
        }

        static bool Expected(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                ex is NotSupportedException || ex is System.Security.SecurityException;
        }

        sealed class Project
        {
            internal bool Node, Locked, Python, DotNet, Cargo, Maven, Gradle, PyInstaller;
            readonly List<FileInfo> markers = new List<FileInfo>();

            internal Project(FileSystemInfo[] entries, bool python)
            {
                Python = python;
                foreach (var entry in entries)
                {
                    if ((entry.Attributes & FileAttributes.Directory) != 0 ||
                        UnsafeAttributes(entry.Attributes)) continue;
                    string name = entry.Name.ToLowerInvariant();
                    switch (name)
                    {
                        case "package.json": Node = true; break;
                        case "package-lock.json": case "npm-shrinkwrap.json": case "pnpm-lock.yaml":
                        case "yarn.lock": case "bun.lock": case "bun.lockb": Locked = true; break;
                        case "pyproject.toml": case "requirements.txt": case "setup.py":
                        case "pipfile": case "pytest.ini": case "tox.ini": Python = true; break;
                        case "cargo.toml": Cargo = true; break;
                        case "pom.xml": Maven = true; break;
                        case "build.gradle": case "build.gradle.kts": Gradle = true; break;
                        default:
                            string ext = Path.GetExtension(name);
                            if (ext == ".spec") PyInstaller = true;
                            else if (ext == ".csproj" || ext == ".fsproj" || ext == ".vbproj") DotNet = true;
                            else
                            {
                                if (ext == ".py" || ext == ".pyw") Python = true;
                                continue;
                            }
                            break;
                    }
                    markers.Add((FileInfo)entry);
                }
                markers.Sort((a, b) => String.CompareOrdinal(a.Name, b.Name));
            }

            internal void WriteEvidence(BinaryWriter writer)
            {
                writer.Write(markers.Count);
                foreach (var file in markers)
                {
                    writer.Write(file.Name);
                    writer.Write(file.Length);
                    writer.Write(file.CreationTimeUtc.Ticks);
                    writer.Write(file.LastWriteTimeUtc.Ticks);
                }
            }

            internal Category? Classify(string name, out string block)
            {
                block = null;
                switch (name)
                {
                    case "dist": case "release": case "releases": case "publish":
                    case "out": case "artifacts": case "packages-out":
                        block = "可能包含打包或发布成果";
                        return Category.Release;
                    case "bin":
                        if (!DotNet) return null;
                        block = "可能包含可交付程序";
                        return Category.Release;
                    case "node_modules":
                        if (!Node || !Locked) block = "缺少同级 package.json 或依赖锁文件";
                        return Category.Dependency;
                    case ".venv": case "venv":
                        if (!Python) return null;
                        block = "虚拟环境可能含未记录依赖";
                        return Category.Dependency;
                    case ".pytest_cache": case "htmlcov":
                        if (Python) return Category.Test;
                        break;
                    case "__pycache__": case ".mypy_cache": case ".ruff_cache":
                        if (Python) return Category.Cache;
                        break;
                    case "coverage": case ".nyc_output":
                        if (Node || Python) return Category.Test;
                        break;
                    case "testresults":
                        if (DotNet) return Category.Test;
                        break;
                    case ".parcel-cache": case ".turbo": case ".vite":
                        if (Node) return Category.Cache;
                        break;
                    case ".gradle":
                        if (Gradle) return Category.Cache;
                        break;
                    case "obj":
                        if (DotNet) return Category.Build;
                        break;
                    case "target":
                        if (Cargo || Maven) return Category.Build;
                        break;
                    case "build":
                        if (Gradle || (Python && PyInstaller)) return Category.Build;
                        if (Node || Python)
                        {
                            block = "可能包含发布成果或构建脚本";
                            return Category.Release;
                        }
                        break;
                }
                return null;
            }
        }

        static readonly HashSet<string> Secrets = new HashSet<string>(new[] {
            ".pem", ".key", ".pfx", ".p12", ".jks", ".kdbx", ".keystore", ".ppk",
            ".sqlite", ".sqlite3", ".db", ".mdf", ".sql", ".bak", ".dump", ".p7b",
            ".doc", ".docx", ".xls", ".xlsx", ".pptx", ".pdf", ".kdb", ".gpg", ".ovpn"
        }, Names);
        static readonly HashSet<string> Output = new HashSet<string>(new[] {
            ".bin", ".tmp", ".cache", ".json", ".jsonl", ".xml", ".log", ".dat",
            ".dll", ".pdb", ".obj", ".o", ".a", ".lib", ".so", ".dylib", ".rmeta",
            ".rlib", ".d", ".class", ".tlog", ".res", ".resources", ".baml", ".editorconfig",
            ".up2date", ".props", ".targets", ".rsp", ".lock", ".stamp", ".lastbuildstate",
            ".html", ".htm", ".css", ".png", ".svg", ".ico", ".trx", ".info", ".coverage",
            ".pyc", ".pyo", ".tag", ".timestamp", ".idx", ".hash", ".map", ".crc"
        }, Names);

        static string FileRisk(string candidate, Artifact item, string folder, string name)
        {
            Category kind = item.Kind;
            string ext = Path.GetExtension(name);
            if (name == ".env" || name.StartsWith(".env.", StringComparison.Ordinal) ||
                name.EndsWith(".env", StringComparison.Ordinal) || name == ".npmrc" ||
                name == ".pypirc" || name == ".netrc" || name == "credentials" ||
                name.StartsWith("id_rsa", StringComparison.Ordinal) ||
                name.StartsWith("id_ed25519", StringComparison.Ordinal) ||
                name.StartsWith("secret.", StringComparison.Ordinal) ||
                name.StartsWith("secrets.", StringComparison.Ordinal) ||
                name.StartsWith("password", StringComparison.Ordinal) ||
                name.StartsWith("private.", StringComparison.Ordinal) ||
                name.StartsWith("token.", StringComparison.Ordinal) ||
                name.StartsWith("appsettings.", StringComparison.Ordinal) ||
                name.StartsWith("credentials.", StringComparison.Ordinal) || Secrets.Contains(ext))
                return "含敏感文件或需保留的数据";
            if (candidate == "node_modules" && folder == item.Path && name != ".package-lock.json" &&
                name != ".modules.yaml" && name != ".yarn-integrity" && name != ".pnpm-workspace-state-v1.json")
                return "依赖目录顶层含未识别文件";
            if (kind == Category.Release || kind == Category.Dependency) return null;
            if (candidate == "__pycache__")
                return ext == ".pyc" || ext == ".pyo" ? null : "字节码目录中存在其他文件";
            if (Output.Contains(ext) || name == ".gitignore" || name == "cachedir.tag") return null;
            if (candidate == ".pytest_cache" && (name == "readme.md" || name == "nodeids" ||
                name == "lastfailed" || name == "stepwise" || name == "duration")) return null;
            if (kind == Category.Test && (ext == ".js" || ext == ".jpg")) return null;
            if (candidate == "obj" && (name == "apphost.exe" ||
                name.EndsWith(".filelistabsolute.txt", StringComparison.Ordinal) ||
                name.EndsWith(".g.cs", StringComparison.Ordinal) ||
                name.EndsWith(".assemblyinfo.cs", StringComparison.Ordinal) ||
                name.EndsWith(".assemblyattributes.cs", StringComparison.Ordinal))) return null;
            if (candidate == "pyinstaller" && (ext == ".toc" || ext == ".pyz" || ext == ".pkg" ||
                name == "base_library.zip" || (name.StartsWith("warn-", StringComparison.Ordinal) && ext == ".txt")))
                return null;
            if (candidate == "next-cache" && (ext == ".pack" || ext == ".gz" || ext == ".br" ||
                ext == ".webp" || ext == ".jpg" || ext == ".pack_" || ext == ".old")) return null;
            if (candidate == "target")
            {
                if (name == "invoked.timestamp" || name == ".cargo-lock") return null;
                string relative = folder.Substring(item.Path.Length).ToLowerInvariant();
                if (relative.StartsWith(@"\debug\.fingerprint\", StringComparison.Ordinal) && ext.Length == 0)
                {
                    foreach (var prefix in new[] { "dep-", "bin-", "lib-", "test-", "example-",
                        "build-script-", "run-build-script-", "output-" })
                        if (name.StartsWith(prefix, StringComparison.Ordinal)) return null;
                }
                if (relative.StartsWith(@"\debug\build\", StringComparison.Ordinal) &&
                    (name == "output" || name == "root-output" || name == "stderr" ||
                    name == "build-script-build.exe" || (ext == ".exe" &&
                    name.StartsWith("build_script_build-", StringComparison.Ordinal)))) return null;
                if (relative == @"\debug\deps" && ext == ".exe") return null;
            }
            return "存在未识别的文件或可交付成果";
        }

        sealed class Walker
        {
            readonly CancellationToken cancellation;
            readonly Action<string> progress;
            readonly string target;
            readonly ScanReport report = new ScanReport();
            readonly Stopwatch timer = Stopwatch.StartNew();
            string root;

            internal Walker(CancellationToken cancel, Action<string> update, string only)
            {
                cancellation = cancel;
                progress = update;
                target = only;
            }

            void Tick(string path)
            {
                cancellation.ThrowIfCancellationRequested();
                if (progress != null && timer.ElapsedMilliseconds >= 175)
                {
                    progress(path);
                    timer.Restart();
                }
            }

            void Warn(string message)
            {
                if (report.Warnings.Count < 100) report.Warnings.Add(message);
                else if (report.Warnings.Count == 100) report.Warnings.Add("另有部分目录未读取");
            }

            internal ScanReport Run(string selected)
            {
                var parents = new List<SafeFileHandle>();
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    string input = (selected ?? "").Replace('/', '\\');
                    if (input.Length < 3 || !Char.IsLetter(input[0]) || input[1] != ':' ||
                        input[2] != '\\' || input.IndexOf(':', 2) >= 0)
                        throw new IOException();
                    string volume = input.Substring(0, 3);
                    var type = new DriveInfo(volume).DriveType;
                    if (type != DriveType.Fixed) throw new IOException();
                    string path = volume;
                    foreach (var part in input.Substring(3).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!PlainName(part) || Names.Equals(part, ".git") ||
                            Names.Equals(part, "$Recycle.Bin")) throw new IOException();
                        parents.Add(OpenDirectory(path));
                        path = Path.Combine(path, part);
                    }
                    if (path == volume) throw new IOException();
                    root = Path.GetFullPath(path);
                    Walk(root, null, false, false, null);
                }
                catch (Exception ex)
                {
                    if (!Expected(ex)) throw;
                    Warn("请选择本地固定盘上的项目文件夹，不支持整盘、回收站、链接或 Git 元数据路径");
                }
                finally
                {
                    foreach (var parent in parents) parent.Dispose();
                }
                return report;
            }

            void Walk(string path, string repo, bool python, bool keep, List<Artifact> pending, Project nextParent = null)
            {
                Tick(path);
                var enclosing = pending;
                try
                {
                    using (OpenDirectory(path))
                    {
                        var entries = new DirectoryInfo(path).GetFileSystemInfos();
                        var unique = new HashSet<string>(Names);
                        foreach (var entry in entries)
                        {
                            if (!unique.Add(entry.Name)) throw new IOException();
                            if (Names.Equals(entry.Name, Keep)) keep = true;
                            if (!Names.Equals(entry.Name, ".git")) continue;
                            if (UnsafeAttributes(entry.Attributes)) throw new IOException();
                            repo = path;
                            pending = new List<Artifact>();
                            python = false;
                            ++report.RepoCount;
                        }
                        if (nextParent != null && repo == path) return;
                        Project project = nextParent ?? (repo == null ? null : new Project(entries, python));
                        foreach (var child in entries)
                        {
                            Tick(path);
                            if (Names.Equals(child.Name, ".git") || Names.Equals(child.Name, "$Recycle.Bin") ||
                                (child.Attributes & FileAttributes.Directory) == 0) continue;
                            if (!PlainName(child.Name)) { Warn("跳过异常名称，所在目录 " + path); continue; }
                            string sub = child.FullName;
                            if (target != null && target != sub &&
                                !target.StartsWith(sub + "\\", StringComparison.Ordinal)) continue;
                            string block = null;
                            string candidate = child.Name.ToLowerInvariant();
                            if (nextParent != null && candidate != "cache") continue;
                            if (nextParent == null && project != null && project.Node && candidate == ".next")
                            {
                                if (!UnsafeAttributes(child.Attributes)) Walk(sub, repo, false, keep, pending, project);
                                else Warn("跳过链接或离线目录 " + sub);
                                continue;
                            }
                            Category? kind = project == null ? null : project.Classify(candidate, out block);
                            if (nextParent != null) { candidate = "next-cache"; kind = Category.Cache; }
                            if (candidate == "build" && project != null && project.Python && project.PyInstaller && !project.Gradle)
                                candidate = "pyinstaller";
                            if (kind.HasValue)
                            {
                                if (target != null && sub != target) continue;
                                var item = new Artifact { Root = root, Repo = repo, Path = sub,
                                    Kind = kind.Value, Block = keep ? Protected : block };
                                if (UnsafeAttributes(child.Attributes)) item.Block = "链接或离线目录，未读取";
                                else Measure(item, candidate, project);
                                report.Items.Add(item);
                                if (item.Allowed) pending.Add(item);
                            }
                            else if (UnsafeAttributes(child.Attributes)) Warn("跳过链接或离线目录 " + sub);
                            else if (sub != target) Walk(sub, repo, project != null && project.Python, keep, pending);
                        }
                        // One repository batch, including Python caches nested below its project root.
                        if (repo == path && pending.Count > 0)
                        {
                            Tick(path);
                            GitGuard.CheckMany(repo, pending);
                            cancellation.ThrowIfCancellationRequested();
                            // A child can ignore an output that an enclosing repository
                            // still tracks. Check every scanned ancestor, even on recheck.
                            if (enclosing != null)
                                foreach (var item in pending)
                                    if (item.Allowed) enclosing.Add(item);
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!Expected(ex)) throw;
                    if (path == repo && pending != null)
                        foreach (var item in pending) item.Block = Uncertain;
                    Warn("目录不可访问或存在不安全路径 " + path);
                }
            }

            void Measure(Artifact item, string name, Project project)
            {
                using (var digest = SHA256.Create())
                using (var stream = new CryptoStream(Stream.Null, digest, CryptoStreamMode.Write))
                using (var writer = new BinaryWriter(stream, new UTF8Encoding(false, true)))
                {
                    project.WriteEvidence(writer);
                    Sum(item.Path, name, item, writer);
                    writer.Flush();
                    stream.FlushFinalBlock();
                    item.Signature = Convert.ToBase64String(digest.Hash);
                }
                cancellation.ThrowIfCancellationRequested();
            }

            void Sum(string path, string candidate, Artifact item, BinaryWriter writer)
            {
                Tick(path);
                try
                {
                    using (var folder = OpenDirectory(path))
                    {
                        Record(folder, path, true, item, writer);
                        var entries = new DirectoryInfo(path).GetFileSystemInfos();
                        Array.Sort(entries, (a, b) => String.CompareOrdinal(a.Name, b.Name));
                        foreach (var entry in entries)
                        {
                            Tick(path);
                            string name = entry.Name.ToLowerInvariant();
                            if (name == Keep) item.Block = Protected;
                            if (name == "$recycle.bin")
                            {
                                item.Block = item.Block ?? "包含回收站目录";
                                continue;
                            }
                            if (name == ".git" || name == ".hg" || name == ".svn")
                            {
                                item.Block = item.Block ?? "含嵌套仓库，已跳过其元数据";
                                continue;
                            }
                            if (!PlainName(entry.Name) || UnsafeAttributes(entry.Attributes))
                            {
                                item.Block = item.Block ?? "存在链接、离线文件或异常路径";
                                continue;
                            }
                            if ((entry.Attributes & FileAttributes.Directory) != 0)
                            {
                                if (name == ".ssh" || name == ".aws" || name == ".gnupg" ||
                                    name == "publish" || name == "releases" ||
                                    (item.Kind != Category.Dependency && ((name == "release" && candidate != "obj") || name == "dist")))
                                    item.Block = item.Block ?? "含私有配置或发布目录";
                                Sum(entry.FullName, candidate, item, writer);
                            }
                            else
                            {
                                item.Block = item.Block ?? FileRisk(candidate, item, path, name);
                                using (var file = Open(entry.FullName))
                                    Record(file, entry.FullName, false, item, writer);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!Expected(ex)) throw;
                    item.Block = Uncertain;
                }
            }
        }

        // Hold ancestor handles without FILE_SHARE_DELETE while descending. The final path
        // check also rejects redirected roots and short names that could conceal ".git".
        static SafeFileHandle Open(string path)
        {
            var handle = CreateFileW(path, 0x80, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open,
                0x02000000 | 0x00200000, IntPtr.Zero);
            if (!handle.IsInvalid) return handle;
            handle.Dispose();
            throw new IOException();
        }

        static SafeFileHandle OpenDirectory(string path)
        {
            var handle = Open(path);
            try
            {
                FileData data;
                if (!GetFileInformationByHandle(handle, out data) || UnsafeAttributes(data.Attributes) ||
                    (data.Attributes & FileAttributes.Directory) == 0) throw new IOException();
                var buffer = new StringBuilder(1024);
                uint count = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                if (count == 0 || count >= buffer.Capacity ||
                    !Names.Equals(buffer.ToString(), @"\\?\" + path)) throw new IOException();
                return handle;
            }
            catch { handle.Dispose(); throw; }
        }

        // Hash metadata, including NTFS change time and file identity. Never read file contents.
        static void Record(SafeFileHandle handle, string path, bool dir, Artifact item, BinaryWriter writer)
        {
            FileData data;
            BasicData basic;
            if (!GetFileInformationByHandle(handle, out data) || UnsafeAttributes(data.Attributes) ||
                ((data.Attributes & FileAttributes.Directory) != 0) != dir ||
                !GetFileInformationByHandleEx(handle, 0, out basic, Marshal.SizeOf(typeof(BasicData))))
                throw new IOException();
            if (!dir && data.Links != 1) item.Block = item.Block ?? "存在硬链接，无法判断共享范围";
            long length = ((long)data.SizeHigh << 32) | data.SizeLow;
            writer.Write(path);
            writer.Write((uint)data.Attributes);
            writer.Write(data.Volume);
            writer.Write(data.IndexHigh);
            writer.Write(data.IndexLow);
            writer.Write(length);
            writer.Write(basic.Created);
            writer.Write(basic.Written);
            writer.Write(basic.Changed);
            var modified = DateTime.FromFileTimeUtc(basic.Written);
            if (modified > item.LastUtc) item.LastUtc = modified;
            if (!dir)
            {
                if (length < 0 || item.Bytes > Int64.MaxValue - length) throw new IOException();
                item.Files++;
                item.Bytes += length;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FileData
        {
            public FileAttributes Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Access, Written;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct BasicData
        {
            public long Created, Access, Written, Changed;
            public uint Attributes;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
            FileMode mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder buffer, uint size, uint flags);
        [DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileData data);
        [DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int info, out BasicData data, int size);
    }
}
