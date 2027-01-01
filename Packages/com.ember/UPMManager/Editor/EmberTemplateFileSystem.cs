// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
#if UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
#endif

namespace Ember.UPMManager.Editor
{
    /// <summary>
    /// 模板文件系统边界。Windows 扩展路径仅传给 System.IO；枚举结果恢复调用方的普通路径，
    /// 不改变相对路径、AssetDatabase 路径、hash 或计划中的路径。仍受卷的组件长度及权限限制。
    /// </summary>
    public static class EmberTemplateFileSystem
    {
        #region 内部方法
        internal static string NativePath(string path)
        {
            if (Path.DirectorySeparatorChar != '\\' || string.IsNullOrEmpty(path)) return path;
            string logical = path.Replace('/', '\\');
            if (logical.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) logical = @"\\" + logical.Substring(8);
            else if (logical.StartsWith(@"\\?\", StringComparison.Ordinal)
                && logical.Length >= 7 && char.IsLetter(logical[4]) && logical[5] == ':' && logical[6] == '\\') logical = logical.Substring(4);
            else if (logical.StartsWith(@"\\?\", StringComparison.Ordinal) || logical.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new ArgumentException("模板 IO 拒绝设备路径：" + path);
            for (int start = 0; start < logical.Length;)
            {
                int end = logical.IndexOf('\\', start);
                if (end < 0) end = logical.Length;
                int length = end - start;
                if (length > 0)
                {
                    char tail = logical[end - 1];
                    bool parent = length == 2 && logical[start] == '.' && tail == '.';
                    if (tail == ' ' || (tail == '.' && length != 1 && !parent))
                        throw new ArgumentException("模板 IO 拒绝尾空格/尾点路径：" + path);
                }
                start = end + 1;
            }
            string full = Path.GetFullPath(logical).Replace('/', '\\');
            return full.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\\?\UNC\" + full.Substring(2) : @"\\?\" + full;
        }

        private static string[] LogicalEntries(string root, string nativeRoot, string[] entries)
        {
            if (Path.DirectorySeparatorChar != '\\') return entries;
            string prefix = nativeRoot.TrimEnd('\\', '/') + "\\";
            int length = prefix.Length - 1;
            for (int i = 0; i < entries.Length; i++)
            {
                if (!entries[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("文件枚举超出请求根目录：" + root);
                entries[i] = Path.Combine(root, entries[i].Substring(length).TrimStart('\\', '/'));
            }
            return entries;
        }

        private static T Access<T>(string operation, string path, Func<T> action)
        {
            try { return action(); }
            catch (Exception error) { error.Data["EmberIOOperation"] = operation; error.Data["EmberIOPath"] = path; throw; }
        }

        private static void Access(string operation, string path, Action action)
        {
            Access(operation, path, () => { action(); return true; });
        }

        private static IEnumerable<string> ReadLines(string path)
        {
            using var iterator = Access("ReadLines", path, () => System.IO.File.ReadLines(NativePath(path)).GetEnumerator());
            while (Access("ReadLines", path, () => iterator.MoveNext())) yield return iterator.Current;
        }

        private static bool Exists(string path, bool directory)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try { return (System.IO.File.GetAttributes(NativePath(path)) & FileAttributes.Directory) != 0 ? directory : !directory; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        /// <summary>原始文件 MD5；仅最终流边界转换路径，不作文本规范化。</summary>
        public static string RawMD5(string path)
        {
            using var stream = File.OpenRead(path);
            using var algorithm = System.Security.Cryptography.MD5.Create();
            return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        #endregion

        // --------------------------------------------------------

        #region 外部方法
        public static class File
        {
#if UNITY_EDITOR_WIN
            [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
                ExactSpelling = true, SetLastError = true)]
            private static extern uint GetFileAttributesW(string path);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
            private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
                FileMode mode, uint flags, IntPtr template);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool GetFileSizeEx(SafeFileHandle handle, out long size);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool ReadFile(SafeFileHandle handle, [Out] byte[] bytes, int length, out int count, IntPtr overlapped);

            [StructLayout(LayoutKind.Sequential)]
            private struct UnicodeName
            {
                internal ushort Length, Capacity;
                internal IntPtr Buffer;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct ObjectAttributes
            {
                internal int Length;
                internal IntPtr Root, Name;
                internal uint Flags;
                internal IntPtr Descriptor, QualityOfService;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct IoStatus
            {
                internal IntPtr Status, Information;
            }

            [DllImport("ntdll.dll", ExactSpelling = true)]
            private static extern int NtOpenFile(out SafeFileHandle file, uint access, ref ObjectAttributes attributes,
                out IoStatus status, FileShare share, uint options);

            // 输入清单扫描专用。Windows 在同一次打开中拒绝整条路径的重解析，
            // 不在检查父目录后再以允许跟随链接的方式打开。其余路径由调用方执行原有逐级复核。
            public static byte[] ReadScanBytesWithoutLinks(string path)
                => ReadScanBytesWithoutLinks(path, null, out _);

            // 身份和内容必须取自同一句柄。只在完整读取后、关闭句柄前采集身份。
            internal static byte[] ReadScanBytesWithoutLinks(string path, Func<string, SafeFileHandle, string> identify,
                out string identity)
            {
                identity = null;
                path = path.Replace('/', '\\');
                if (Environment.OSVersion.Version.Major < 10 || path.Length < 3 || path[1] != ':' ||
                    path[2] != '\\' || !char.IsLetter(path[0])) return null;
                var native = NativePath(path);
                if (native.Length != path.Length + 4 || !native.EndsWith(path, StringComparison.Ordinal)
                    || native.Length > 32766) return null;
                string name = @"\??\" + path;
                var text = new UnicodeName
                {
                    Length = (ushort)(name.Length * 2), Capacity = (ushort)((name.Length + 1) * 2),
                    Buffer = Marshal.StringToHGlobalUni(name)
                };
                IntPtr pointer = IntPtr.Zero;
                try
                {
                    pointer = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeName>());
                    Marshal.StructureToPtr(text, pointer, false);
                    const uint dontReparse = 0x1000, caseInsensitive = 0x40;
                    const uint synchronousNonAlert = 0x20, nonDirectory = 0x40;
                    var attributes = new ObjectAttributes
                    {
                        Length = Marshal.SizeOf<ObjectAttributes>(), Name = pointer, Flags = dontReparse | caseInsensitive
                    };
                    int status = NtOpenFile(out var file, 0x80100000, ref attributes, out _, FileShare.Read,
                        synchronousNonAlert | nonDirectory);
                    using (file)
                    {
                        if (status != 0)
                            throw new IOException($"模板输入拒绝重解析或无法只读打开（NTSTATUS 0x{status:X8}）：{path}");
                        var bytes = ReadScanHandle(path, file);
                        if (bytes != null && identify != null) identity = identify(path, file);
                        return bytes;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pointer);
                    Marshal.FreeHGlobal(text.Buffer);
                }
            }

            // 仅供高频小文件只读扫描。与 OpenRead 一样只共享读，短读或长度变化直接阻断。
            public static byte[] ReadScanBytes(string path)
            {
                string native = NativePath(path);
                using var handle = CreateFileW(native, 0x80000000, FileShare.Read, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
                return ReadScanHandle(path, handle);
            }

            private static byte[] ReadScanHandle(string path, SafeFileHandle handle)
            {
                if (handle.IsInvalid || !GetFileSizeEx(handle, out long size))
                    throw new IOException("无法读取模板文件：" + path, new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                if (size > 16 * 1024 * 1024) return null;
                var bytes = new byte[(int)size];
                if (size != 0 && (!ReadFile(handle, bytes, bytes.Length, out int count, IntPtr.Zero) || count != size))
                    throw new IOException("模板文件读取不完整：" + path);
                if (!GetFileSizeEx(handle, out long after) || after != size)
                    throw new IOException("读取期间模板文件长度变化：" + path);
                return bytes;
            }

            // 仅普通本机绝对路径使用快路径。每一层仍查询磁盘，不缓存属性或链接判定。
            public static bool TryValidateLocalLinks(string full)
            {
                if (full.Length < 3 || full[1] != ':' || full[2] != '\\' || !char.IsLetter(full[0])) return false;
                string native = NativePath(full);
                if (native.Length != full.Length + 4 || !native.EndsWith(full, StringComparison.Ordinal)) return false;
                const int driveRoot = 7; // 扩展路径前缀和盘符根
                for (;;)
                {
                    uint bits = GetFileAttributesW(native);
                    if (bits == uint.MaxValue)
                    {
                        int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                        if (error != 2 && error != 3) return false; // 其他错误交给原始路径处理并保留异常上下文
                    }
                    else if ((bits & (uint)FileAttributes.ReparsePoint) != 0)
                        throw new IOException("模板事务拒绝符号链接/junction：" + native.Substring(4));
                    if (native.Length == driveRoot) return true;
                    native = native.Substring(0, Math.Max(driveRoot, native.LastIndexOf('\\')));
                }
            }
#endif
            public static bool Exists(string path) => Access("Exists", path, () => EmberTemplateFileSystem.Exists(path, false));
            public static byte[] ReadAllBytes(string path) => Access("ReadAllBytes", path, () => System.IO.File.ReadAllBytes(NativePath(path)));
            public static string ReadAllText(string path) => Access("ReadAllText", path, () => System.IO.File.ReadAllText(NativePath(path)));
            public static string ReadAllText(string path, Encoding encoding) => Access("ReadAllText", path, () => System.IO.File.ReadAllText(NativePath(path), encoding));
            public static string[] ReadAllLines(string path) => Access("ReadAllLines", path, () => System.IO.File.ReadAllLines(NativePath(path)));
            public static IEnumerable<string> ReadLines(string path) => Access("ReadLines", path, () => EmberTemplateFileSystem.ReadLines(path));
            public static void WriteAllBytes(string path, byte[] bytes) => Access("WriteAllBytes", path, () => System.IO.File.WriteAllBytes(NativePath(path), bytes));
            public static void WriteAllLines(string path, IEnumerable<string> lines, Encoding encoding) => Access("WriteAllLines", path, () => System.IO.File.WriteAllLines(NativePath(path), lines, encoding));
            public static void WriteAllLines(string path, IEnumerable<string> lines) => Access("WriteAllLines", path, () => System.IO.File.WriteAllLines(NativePath(path), lines));
            public static void WriteAllText(string path, string text, Encoding encoding) => Access("WriteAllText", path, () => System.IO.File.WriteAllText(NativePath(path), text, encoding));
            public static void WriteAllText(string path, string text) => Access("WriteAllText", path, () => System.IO.File.WriteAllText(NativePath(path), text));
            public static void Copy(string source, string destination, bool overwrite = false) => Access("Copy", source + " → " + destination, () => System.IO.File.Copy(NativePath(source), NativePath(destination), overwrite));
            public static void Move(string source, string destination) => Access("Move", source + " → " + destination, () => System.IO.File.Move(NativePath(source), NativePath(destination)));
            public static void Delete(string path) => Access("Delete", path, () => System.IO.File.Delete(NativePath(path)));
            public static FileStream OpenRead(string path, FileShare share = FileShare.Read) => Access("OpenRead", path, () => new FileStream(NativePath(path), FileMode.Open, FileAccess.Read, share));
            public static FileStream CreateNewLease(string path) => Access("CreateNewLease", path, () => new FileStream(NativePath(path), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read));
            public static long Length(string path) => Access("Length", path, () => new FileInfo(NativePath(path)).Length);
            public static DateTime GetLastWriteTimeUtc(string path) => Access("GetLastWriteTimeUtc", path, () => System.IO.File.GetLastWriteTimeUtc(NativePath(path)));
            public static FileAttributes GetAttributes(string path) => Access("GetAttributes", path, () => System.IO.File.GetAttributes(NativePath(path)));
        }

        public static class Directory
        {
            public static bool Exists(string path) => Access("Exists", path, () => EmberTemplateFileSystem.Exists(path, true));
            public static void CreateDirectory(string path) => Access("CreateDirectory", path, () => System.IO.Directory.CreateDirectory(NativePath(path)));
            public static DirectoryInfo GetParent(string path) => System.IO.Directory.GetParent(path);
            public static void Delete(string path, bool recursive = false) => Access("Delete", path, () => System.IO.Directory.Delete(NativePath(path), recursive));
            public static void Move(string source, string destination) => Access("Move", source + " → " + destination, () => System.IO.Directory.Move(NativePath(source), NativePath(destination)));
            public static string[] GetFiles(string path, string pattern = "*", SearchOption option = SearchOption.TopDirectoryOnly)
            {
                string native = NativePath(path);
                return LogicalEntries(path, native, System.IO.Directory.GetFiles(native, pattern, option));
            }
            public static string[] GetDirectories(string path, string pattern = "*", SearchOption option = SearchOption.TopDirectoryOnly)
            {
                string native = NativePath(path);
                return LogicalEntries(path, native, System.IO.Directory.GetDirectories(native, pattern, option));
            }
            public static string[] GetFileSystemEntries(string path)
            {
                string native = NativePath(path);
                return LogicalEntries(path, native, System.IO.Directory.GetFileSystemEntries(native));
            }
            /// <summary>单层枚举同时取得目录项属性，避免为每个文件再打开路径查询属性。</summary>
            public static IEnumerable<(string path, FileAttributes attributes, long length, long ticks)> InspectEntries(string path)
            {
                foreach (var info in new DirectoryInfo(NativePath(path)).GetFileSystemInfos())
                {
                    string entry = Path.Combine(path, info.Name);
                    // 父路径已由 NativePath 验证。FileSystemInfo.Name 是枚举得到的单个组件。
                    if (Path.DirectorySeparatorChar == '\\' && (info.Name.EndsWith(".", StringComparison.Ordinal)
                        || info.Name.EndsWith(" ", StringComparison.Ordinal)))
                        throw new ArgumentException("模板 IO 拒绝尾空格/尾点路径：" + entry);
                    var attributes = info.Attributes;
                    long length = info is FileInfo file && (attributes & FileAttributes.ReparsePoint) == 0 ? file.Length : 0;
                    yield return (entry, attributes, length, info.LastWriteTimeUtc.Ticks);
                }
            }
            public static IEnumerable<string> EnumerateFileSystemEntries(string path) => Access("EnumerateFileSystemEntries", path, () => GetFileSystemEntries(path));
        }
        #endregion
    }
}
