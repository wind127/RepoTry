using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RepoTry
{
    internal static class Recycle
    {
        private const uint FOF_SILENT = 0x0004;
        private const uint FOF_NOCONFIRMATION = 0x0010;
        private const uint FOF_NOERRORUI = 0x0400;
        private const uint FOFX_RECYCLEONDELETE = 0x00080000;
        private const uint FOFX_EARLYFAILURE = 0x00100000;
        private const uint FOFX_ADDUNDORECORD = 0x20000000;
        private const uint TSF_DELETE_RECYCLE_IF_POSSIBLE = 0x80;
        private const int E_ABORT = unchecked((int)0x80004004);

        // The caller has confirmed and re-scanned exactly one artifact tree.
        // Never use Directory.Delete or a second deletion API as a fallback.
        internal static void Send(string fullPath)
        {
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                throw new InvalidOperationException("系统回收站操作需要 STA 线程。");
            if (Environment.OSVersion.Platform != PlatformID.Win32NT ||
                Environment.OSVersion.Version < new Version(6, 2))
                throw new PlatformNotSupportedException("系统不支持所需的回收站操作。");

            ValidateDirectory(fullPath);
            IFileOperation operation = (IFileOperation)new FileOperation();
            IShellItem item = null;
            try
            {
                Guid iid = typeof(IShellItem).GUID;
                Check(SHCreateItemFromParsingName(fullPath, IntPtr.Zero, ref iid, out item));
                string shellPath;
                Check(item.GetDisplayName(0x80058000, out shellPath)); // SIGDN_FILESYSPATH
                if (!string.Equals(shellPath, fullPath, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("系统解析出的目录与所选目录不一致。");

                var guard = new RecycleGuard(fullPath);
                Check(operation.SetOperationFlags(FOFX_RECYCLEONDELETE | FOFX_ADDUNDORECORD |
                    FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOFX_EARLYFAILURE));
                Check(operation.DeleteItem(item, guard)); // Queues the operation only.
                int result = operation.PerformOperations();
                bool aborted;
                int status = operation.GetAnyOperationsAborted(out aborted);
                if (guard.Refused)
                    throw new IOException("不能确认此目录可安全放入回收站，已取消操作。");
                Check(status);
                if (guard.DeleteResult < 0) Check(guard.DeleteResult);
                Check(result);
                if (aborted || !guard.Recycled)
                    throw new IOException("未确认目录已移入回收站，请检查原目录和回收站。");
            }
            finally
            {
                if (item != null) Marshal.ReleaseComObject(item);
                Marshal.ReleaseComObject(operation);
            }
        }

        private static void ValidateDirectory(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length <= 3 || path.Length >= 260 ||
                path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 ||
                !string.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                throw new IOException("仅支持本地磁盘上规范的非根目录路径。");

            string current = path.Substring(0, 3);
            if (new DriveInfo(current).DriveType != DriveType.Fixed)
                throw new IOException("仅支持本地固定磁盘上的目录。");

            // Check from the drive down, stopping before entering a junction or symlink.
            foreach (string part in path.Substring(3).Split('\\'))
            {
                if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal) ||
                    part.EndsWith(" ", StringComparison.Ordinal) ||
                    part.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                    part.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("目录路径包含受保护或无效的名称。");
                current = Path.Combine(current, part);
                FileAttributes attributes = File.GetAttributes(current);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new IOException("目录或其父路径是链接、重解析点或已发生变化。");
            }
        }

        private static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1));
            if (hr != 0) throw new IOException("系统未确认回收站操作成功。");
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        private sealed class RecycleGuard : IFileOperationProgressSink
        {
            private readonly string path;
            private bool approved;
            internal bool Refused, Recycled;
            internal int DeleteResult;

            internal RecycleGuard(string path) { this.path = path; }

            // The shell can propose a permanent deletion even when recycling was
            // requested. Veto it before execution, including any subsequent retry.
            public int PreDeleteItem(uint flags, IntPtr item)
            {
                if (!approved && !Refused && item != IntPtr.Zero &&
                    (flags & TSF_DELETE_RECYCLE_IF_POSSIBLE) != 0)
                {
                    try
                    {
                        ValidateDirectory(path);
                        approved = true;
                        return 0;
                    }
                    catch (Exception) { /* Fail closed across the COM boundary. */ }
                }
                Refused = true;
                return E_ABORT;
            }

            public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr recycledItem)
            {
                DeleteResult = result;
                Recycled = approved && result >= 0 && recycledItem != IntPtr.Zero;
                return Recycled ? 0 : E_ABORT;
            }

            public int StartOperations() { return 0; }
            public int FinishOperations(int result) { return 0; }
            public int PreRenameItem(uint f, IntPtr i, IntPtr n) { return E_ABORT; }
            public int PostRenameItem(uint f, IntPtr i, IntPtr n, int r, IntPtr t) { return 0; }
            public int PreMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n) { return E_ABORT; }
            public int PostMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr t) { return 0; }
            public int PreCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n) { return E_ABORT; }
            public int PostCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr t) { return 0; }
            public int PreNewItem(uint f, IntPtr d, IntPtr n) { return E_ABORT; }
            public int PostNewItem(uint f, IntPtr d, IntPtr n, IntPtr p, uint a, int r, IntPtr t) { return 0; }
            public int UpdateProgress(uint total, uint current) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }

        // Windows SDK ShObjIdl_core.h. Keep the native vtable order and HRESULTs.
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context,
            ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            [PreserveSig] int GetParent(out IntPtr parent);
            [PreserveSig] int GetDisplayName(uint type, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
        private class FileOperation { }

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            [PreserveSig] int Advise(IFileOperationProgressSink sink, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetOperationFlags(uint flags);
            [PreserveSig] int SetProgressMessage(IntPtr message);
            [PreserveSig] int SetProgressDialog(IntPtr dialog);
            [PreserveSig] int SetProperties(IntPtr properties);
            [PreserveSig] int SetOwnerWindow(IntPtr window);
            [PreserveSig] int ApplyPropertiesToItem(IntPtr item);
            [PreserveSig] int ApplyPropertiesToItems(IntPtr items);
            [PreserveSig] int RenameItem(IntPtr item, IntPtr name, IntPtr sink);
            [PreserveSig] int RenameItems(IntPtr items, IntPtr name);
            [PreserveSig] int MoveItem(IntPtr item, IntPtr folder, IntPtr name, IntPtr sink);
            [PreserveSig] int MoveItems(IntPtr items, IntPtr folder);
            [PreserveSig] int CopyItem(IntPtr item, IntPtr folder, IntPtr name, IntPtr sink);
            [PreserveSig] int CopyItems(IntPtr items, IntPtr folder);
            [PreserveSig] int DeleteItem(IShellItem item, IFileOperationProgressSink sink);
            [PreserveSig] int DeleteItems(IntPtr items);
            [PreserveSig] int NewItem(IntPtr folder, uint attributes, IntPtr name, IntPtr template, IntPtr sink);
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }
    }

    [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint f, IntPtr i, IntPtr n);
        [PreserveSig] int PostRenameItem(uint f, IntPtr i, IntPtr n, int r, IntPtr t);
        [PreserveSig] int PreMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n);
        [PreserveSig] int PostMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr t);
        [PreserveSig] int PreCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n);
        [PreserveSig] int PostCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr t);
        [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
        [PreserveSig] int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr recycledItem);
        [PreserveSig] int PreNewItem(uint f, IntPtr d, IntPtr n);
        [PreserveSig] int PostNewItem(uint f, IntPtr d, IntPtr n, IntPtr p, uint a, int r, IntPtr t);
        [PreserveSig] int UpdateProgress(uint total, uint current);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
