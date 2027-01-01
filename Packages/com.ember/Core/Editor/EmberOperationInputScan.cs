// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;

namespace Ember.Core.Editor
{
    /// <summary>仅供单轮只读复核，保持 RawTree 的路径顺序、空目录和原始字节格式。后台不调用 Unity。</summary>
    internal sealed class EmberOperationInputScan
    {
        #region 内部参数
        private readonly Task<Dictionary<string, string>> _task;
        private int _completed, _total;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private static void Collect(string root, string relative,
            SortedDictionary<string, (bool directory, long length, long ticks)> entries)
        {
            string path = EmberTemplateRawTree.At(root, relative);
            EmberTemplateTransaction.ValidatePathLinks(path);
            if (relative.Length == 0)
            {
                if (F.Exists(path)) { entries.Add("", (false, F.Length(path), F.GetLastWriteTimeUtc(path).Ticks)); return; }
                if (!D.Exists(path)) return;
                entries.Add("", (true, 0, 0));
            }
            foreach (var info in D.InspectEntries(path))
            {
                if ((info.attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("模板输入不能含符号链接或 junction：" + info.path);
                string name = Path.GetFileName(info.path);
                string child = relative.Length == 0 ? name : relative + "/" + name;
                bool directory = (info.attributes & FileAttributes.Directory) != 0;
                entries.Add(child, (directory, info.length, info.ticks));
                if (directory) Collect(root, child, entries);
            }
        }

        private Dictionary<string, string> Scan(string[] roots, Func<string[]> recoveryCheck)
        {
            var trees = roots.ToDictionary(root => root, root =>
            {
                var entries = new SortedDictionary<string, (bool directory, long length, long ticks)>(StringComparer.Ordinal);
                Collect(root, "", entries);
                if (new HashSet<string>(entries.Keys, StringComparer.OrdinalIgnoreCase).Count != entries.Count)
                    throw new IOException("事务树存在大小写别名：" + root);
                return entries;
            }, StringComparer.Ordinal);

            var files = trees.SelectMany(tree => tree.Value.Where(e => !e.Value.directory)
                .Select(e => EmberTemplateRawTree.At(tree.Key, e.Key))).ToArray();
            var hashes = new string[files.Length];
            Volatile.Write(ref _total, files.Length);
            Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
            {
                hashes[i] = InputValue(files[i]);
                Interlocked.Increment(ref _completed);
            });

            RecoveryPaths = recoveryCheck?.Invoke() ?? Array.Empty<string>();
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            int index = 0;
            foreach (var tree in trees)
            {
                // 属性只用于拒绝跨帧扫描时的变化，绝不据此跳过文件哈希。
                var current = new SortedDictionary<string, (bool directory, long length, long ticks)>(StringComparer.Ordinal);
                Collect(tree.Key, "", current);
                if (!tree.Value.SequenceEqual(current)) throw new IOException("stale_preview:扫描期间目录或文件变化：" + tree.Key);
                result.Add(tree.Key, string.Join("\n", tree.Value.Select(e => e.Key + "\t" + (e.Value.directory ? "D" : hashes[index++]))));
            }
            return result;
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal static string InputValue(string path)
        {
#if UNITY_EDITOR_WIN
            var bytes = F.ReadScanBytesWithoutLinks(path);
            if (bytes != null) return EmberTemplateRawTree.BytesValue(bytes);
#endif
            return EmberTemplateRawTree.FileValue(path);
        }

        internal string[] RecoveryPaths { get; private set; }
        internal EmberOperationInputScan(IEnumerable<string> paths, Func<string[]> recoveryCheck = null)
        {
            string[] roots = paths.Distinct(StringComparer.Ordinal).ToArray();
            _task = Task.Run(() => Scan(roots, recoveryCheck));
        }

        internal bool Completed => _task.IsCompleted;

        internal void ShowProgress()
        {
            int total = Volatile.Read(ref _total);
            int done = Volatile.Read(ref _completed);
            if (total == 0) EmberTemplateLoadProgress.Report("枚举业务、模板和 Skill 文件");
            else if (total == done) EmberTemplateLoadProgress.Report("复核目录变化");
            else EmberTemplateLoadProgress.Report("校验原始文件与 Skill", done, total);
        }

        internal Dictionary<string, string> Read()
        {
            // 兼容同步 Preview 及不可中断写前检查。排队复核由 update 观察 Completed。
            Task[] wait = { _task };
            while (!_task.IsCompleted)
            {
                ShowProgress();
                if (Task.WaitAny(wait, 200) == 0) break;
            }
            return _task.GetAwaiter().GetResult();
        }
        #endregion
    }
}
