// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;

namespace Ember.Core.Editor
{
    internal enum TemplateCommitPhase { Plan, CreateParent, BeforeBackup, AfterBackup, BeforePlace, AfterPlace, Validate, Rollback, Cleanup, PrepareRecovery, BeforeCreateParent }
    internal enum TemplateCommitStrategy { PreserveCommonDirectories, ReplaceRoots }

    /// <summary>仅本次调用的策略与恢复结果；不改变默认事务策略。</summary>
    internal sealed class EmberTemplateCommitOptions
    {
        #region 内部参数
        internal readonly string StageRoot;
        internal readonly int DataTargetCount;
        internal Action<TemplateCommitPhase, int, int, string> Hook;
        internal Action<int, string> ValidateData;
        internal Action<int, string> ValidateOriginalData;
        internal bool RetainStage;
        internal bool Used;
        internal string Summary;
        internal TemplateCommitStrategy Strategy;
        internal Action FinalValidation;
        internal bool FilesCommitted, RollbackAttempted, RollbackCompleted;
        internal string CleanupStatus = "not_started";
        internal string RecoveryReceiptPath;
        internal Exception CleanupError;
        internal Exception RecoveryReceiptError;
        #endregion

        #region 外部方法
        internal EmberTemplateCommitOptions(string stageRoot, int dataTargetCount)
        { StageRoot = Path.GetFullPath(stageRoot); DataTargetCount = dataTargetCount; }

        internal static EmberTemplateCommitOptions ForWindows(string stageRoot, int dataTargetCount)
            => Application.platform == RuntimePlatform.WindowsEditor ? new EmberTemplateCommitOptions(stageRoot, dataTargetCount) : null;

        internal static TemplateCommitStrategy ConsumerStrategy(RuntimePlatform platform)
            => platform == RuntimePlatform.WindowsEditor ? TemplateCommitStrategy.PreserveCommonDirectories : TemplateCommitStrategy.ReplaceRoots;

        internal static EmberTemplateCommitOptions ForConsumerReplacement(string stageRoot, int dataTargetCount)
            => new EmberTemplateCommitOptions(stageRoot, dataTargetCount) { Strategy = ConsumerStrategy(Application.platform) };

        internal void AttachResult(Exception error)
        {
            error.Data["EmberFilesCommitted"] = FilesCommitted;
            error.Data["EmberRollbackAttempted"] = RollbackAttempted;
            error.Data["EmberRollbackCompleted"] = RollbackCompleted;
            error.Data["EmberCleanupStatus"] = CleanupStatus;
            error.Data["EmberCommitStrategy"] = Strategy.ToString();
            if (RetainStage) error.Data["EmberRetainStage"] = StageRoot;
            if (RecoveryReceiptPath != null) error.Data["EmberRecoveryReceipt"] = RecoveryReceiptPath;
            if (CleanupError != null) error.Data["EmberStageCleanupException"] = CleanupError;
            if (RecoveryReceiptError != null) error.Data["EmberRecoveryReceiptError"] = RecoveryReceiptError;
        }
        #endregion
    }

    /// <summary>物理树的原始字节指纹；目录包含真实空目录，不物化虚拟目录。</summary>
    internal sealed class EmberTemplateRawTree
    {
        #region 内部参数
        internal readonly SortedDictionary<string, string> Nodes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        #endregion

        #region 内部方法
        private void Read(string root, string relative, bool topologyOnly)
        {
            string path = At(root, relative);
            EmberTemplateTransaction.ValidatePathLinks(path);
            if (F.Exists(path))
            {
                Nodes.Add(relative, topologyOnly ? "F" : ReadValidatedFile(path));
            }
            else if (D.Exists(path))
            {
                Nodes.Add(relative, "D");
                var children = D.InspectEntries(path).OrderBy(p => p.path, StringComparer.Ordinal).ToArray();
                void ReadChild(EmberTemplateRawTree tree, int index)
                {
                    var child = children[index];
                    if ((child.attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("事务树不能含符号链接或 junction：" + child.path);
                    string name = Path.GetFileName(child.path);
                    string key = relative.Length == 0 ? name : relative + "/" + name;
                    // 枚举结果只用于选择读取方式，不以长度和时间戳替代内容或链接校验。
                    if (!topologyOnly && (child.attributes & FileAttributes.Directory) == 0)
                        tree.Nodes.Add(key, EmberOperationInputScan.InputValue(child.path));
                    else tree.Read(root, key, topologyOnly);
                }
                if (relative.Length == 0 && children.Length >= 4 && !topologyOnly)
                {
                    // 各分支独立验证链接、读取内容，按原顺序合并并传播首个异常。
                    var branches = EmberTemplateTransaction.ReadOrdered(children.Length, i =>
                    {
                        var branch = new EmberTemplateRawTree();
                        ReadChild(branch, i);
                        return branch;
                    });
                    foreach (var branch in branches)
                        foreach (var node in branch.Nodes) Nodes.Add(node.Key, node.Value);
                    return;
                }
                for (int i = 0; i < children.Length; i++) ReadChild(this, i);
            }
        }
        #endregion

        #region 外部方法
        internal static string FileValue(string path)
        {
            EmberTemplateTransaction.ValidatePathLinks(path);
            return ReadValidatedFile(path);
        }
        private static string ReadValidatedFile(string path)
        {
#if UNITY_EDITOR_WIN
            var bytes = F.ReadScanBytes(path);
            if (bytes != null) return BytesValue(bytes);
            EmberTemplateTransaction.ValidatePathLinks(path);
#endif
            using var stream = F.OpenRead(path);
            return StreamValue(stream);
        }
#if UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.DllImport("bcrypt.dll", ExactSpelling = true)]
        private static extern int BCryptHash(IntPtr algorithm, IntPtr secret, int secretLength,
            byte[] input, int length, [System.Runtime.InteropServices.Out] byte[] result, int resultLength);

        private static volatile bool _noCng;
#endif
        internal static byte[] DigestBytes(byte[] bytes)
        {
#if UNITY_EDITOR_WIN
            if (!_noCng)
            {
                try
                {
                    // Windows SDK bcrypt.h 的 BCRYPT_SHA256_ALG_HANDLE，Windows 10 起可用。
                    var result = new byte[32];
                    if (BCryptHash(new IntPtr(0x41), IntPtr.Zero, 0, bytes, bytes.Length, result, result.Length) == 0)
                        return result;
                }
                catch (EntryPointNotFoundException) { _noCng = true; }
                catch (DllNotFoundException) { _noCng = true; }
            }
#endif
            using var hash = SHA256.Create();
            return hash.ComputeHash(bytes);
        }

        internal static string BytesValue(byte[] bytes)
            => "F:" + bytes.Length + ":" + BitConverter.ToString(DigestBytes(bytes)).Replace("-", "");

        internal static string StreamValue(Stream stream)
        {
            long length = stream.Length;
            byte[] digest;
            if (length <= 16 * 1024 * 1024)
            {
                var bytes = new byte[(int)length];
                for (int offset = 0; offset < bytes.Length;)
                {
                    int read = stream.Read(bytes, offset, bytes.Length - offset);
                    if (read == 0) throw new EndOfStreamException("读取模板文件期间长度缩短");
                    offset += read;
                }
                if (stream.ReadByte() != -1) throw new IOException("读取模板文件期间长度增加");
                digest = DigestBytes(bytes);
            }
            else
            {
                using var hash = SHA256.Create();
                digest = hash.ComputeHash(stream);
            }
            return "F:" + length + ":" + BitConverter.ToString(digest).Replace("-", "");
        }
        internal static string At(string root, string relative) => relative.Length == 0 ? root : Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        internal static IEnumerable<string> Paths(string root) => Capture(root, true).Nodes.Keys;
        internal static EmberTemplateRawTree Capture(string root) => Capture(root, false);
        private static EmberTemplateRawTree Capture(string root, bool topologyOnly)
        {
            var tree = new EmberTemplateRawTree();
            tree.Read(root, "", topologyOnly);
            var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in tree.Nodes.Keys)
                if (!aliases.Add(path)) throw new IOException("事务树存在大小写别名：" + root + "/" + path);
            return tree;
        }
        internal EmberTemplateRawTree Subtree(string relative)
        {
            var result = new EmberTemplateRawTree();
            if (!Nodes.TryGetValue(relative, out string value)) return result;
            if (value != "D")
            {
                result.Nodes.Add("", value);
                return result;
            }
            foreach (var node in Nodes)
                if (node.Key == relative || (relative.Length == 0 || node.Key.StartsWith(relative + "/", StringComparison.Ordinal)))
                    result.Nodes.Add(relative.Length == 0 ? node.Key : node.Key.Substring(relative.Length).TrimStart('/'), node.Value);
            return result;
        }
        internal void Verify(string root)
        {
            var current = Capture(root);
            if (!Nodes.SequenceEqual(current.Nodes)) throw new IOException("事务原始字节/路径/物理目录发生变化：" + root);
        }
        #endregion
    }

    internal sealed class EmberTemplateCommitNode
    {
        #region 内部参数
        internal TemplateTransactionTarget Target;
        internal string BackupPath;
        internal int LogicalIndex, PhysicalIndex;
        internal EmberTemplateRawTree OldTree, NewTree;
        internal bool BackupCreated, NewContentPlaced, NewContentRemoved, BackupRestored;
        #endregion
    }

    /// <summary>在共同提交 guard 内冻结的目录差量计划及本次 Recovery 所有权。</summary>
    internal sealed class EmberTemplateCommitPlanner : IDisposable
    {
        #region 内部参数
        private readonly IReadOnlyList<TemplateTransactionTarget> _logical;
        private readonly EmberTemplateCommitOptions _options;
        private readonly Action<TemplateCommitPhase, int, int, string> _hook;
        private readonly Action<int, string> _validateData;
        private readonly Action<int, string> _validateOriginalData;
        private readonly List<EmberTemplateRawTree> _old = new List<EmberTemplateRawTree>();
        private readonly List<EmberTemplateRawTree> _expected = new List<EmberTemplateRawTree>();
        private readonly List<string> _createdParents = new List<string>();
        private readonly List<string> _caseOnly = new List<string>();
        private readonly string _token = Guid.NewGuid().ToString("N");
        private FileStream _lease;
        private bool _owned;
        private string _receiptPath;
        private int _commonDirectories, _skippedFiles;
        private byte[] _leftBuffer, _rightBuffer;
        internal readonly List<EmberTemplateCommitNode> Nodes = new List<EmberTemplateCommitNode>();
        internal string RecoveryRoot { get; }
        #endregion

        #region 内部方法
        private EmberTemplateCommitPlanner(IReadOnlyList<TemplateTransactionTarget> targets, EmberTemplateCommitOptions options)
        {
            _logical = targets; _options = options; _hook = options.Hook; _validateData = options.ValidateData; _validateOriginalData = options.ValidateOriginalData;
            RecoveryRoot = Path.Combine(options.StageRoot, "Recovery~");
        }

        private static bool Overlaps(string a, string b)
        {
            a = Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            b = Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
                || a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || b.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private void Add(int group, string relative)
        {
            var logical = _logical[group];
            string stage = EmberTemplateRawTree.At(logical.StagedPath, relative);
            string destination = EmberTemplateRawTree.At(logical.DestinationPath, relative);
            Nodes.Add(new EmberTemplateCommitNode
            {
                Target = new TemplateTransactionTarget(stage, destination, true),
                LogicalIndex = group, PhysicalIndex = Nodes.Count,
                BackupPath = Path.Combine(RecoveryRoot, group.ToString(), Nodes.Count.ToString()),
                OldTree = _old[group].Subtree(relative), NewTree = _expected[group].Subtree(relative)
            });
        }

        private void Expand(int group, string relative, ILookup<string, string> children = null)
        {
            _old[group].Nodes.TryGetValue(relative, out string old);
            _expected[group].Nodes.TryGetValue(relative, out string next);
            if (old == "D" && next == "D")
            {
                _commonDirectories++;
                children ??= _old[group].Nodes.Keys.Concat(_expected[group].Nodes.Keys)
                    .Where(p => p.Length != 0).Distinct(StringComparer.Ordinal)
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToLookup(p => p.Substring(0, Math.Max(0, p.LastIndexOf('/'))), StringComparer.Ordinal);
                foreach (string child in children[relative]) Expand(group, child, children);
            }
            else if (old != null && old == next && old != "D"
                && RawEqual(EmberTemplateRawTree.At(_logical[group].StagedPath, relative), EmberTemplateRawTree.At(_logical[group].DestinationPath, relative)))
                _skippedFiles++;
            else if (old != null || next != null) Add(group, relative);
        }

        private bool RawEqual(string a, string b)
        {
            using var left = F.OpenRead(a);
            using var right = F.OpenRead(b);
            if (left.Length != right.Length) return false;
            var x = _leftBuffer ??= new byte[65536]; var y = _rightBuffer ??= new byte[65536];
            int n;
            while ((n = left.Read(x, 0, x.Length)) != 0)
            {
                int received = 0;
                while (received < n)
                {
                    int m = right.Read(y, received, n - received);
                    if (m == 0) return false;
                    received += m;
                }
                for (int i = 0; i < n; i++) if (x[i] != y[i]) return false;
            }
            return right.ReadByte() == -1;
        }

        private void ValidateFootprints()
        {
            EmberTemplateTransaction.ValidateDirectorySafety(_options.StageRoot);
            if (!D.Exists(_options.StageRoot)) throw new IOException("本次暂存根不存在：" + _options.StageRoot);
            if (F.Exists(RecoveryRoot) || D.Exists(RecoveryRoot))
            {
                _options.RetainStage = true;
                throw new IOException("Recovery 已被占用，保留未知现场：" + RecoveryRoot);
            }
            for (int i = 0; i < _logical.Count; i++)
            {
                var target = _logical[i];
                string stage = Path.GetFullPath(target.StagedPath);
                if (!stage.StartsWith(_options.StageRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || Overlaps(stage, RecoveryRoot) || Overlaps(_options.StageRoot, target.DestinationPath))
                    throw new IOException("暂存/Recovery/正式目标边界不合法：" + stage);
                string destination = Path.GetFullPath(target.DestinationPath);
                string parent = Path.GetDirectoryName(destination);
                if (D.Exists(parent))
                {
                    string actual = D.GetFileSystemEntries(parent).FirstOrDefault(p => string.Equals(p, destination, StringComparison.OrdinalIgnoreCase));
                    if (actual != null && Path.GetFileName(actual) != Path.GetFileName(destination))
                        throw new IOException("逻辑 root 拼写必须保持不变：" + destination);
                }
                foreach (var other in _logical)
                    if (Overlaps(stage, other.DestinationPath)) throw new IOException("暂存与正式目标互相占用：" + stage);
                for (int j = 0; j < i; j++)
                    if (Overlaps(stage, _logical[j].StagedPath)) throw new IOException("逻辑暂存目标重叠：" + stage);
                if (!string.Equals(Path.GetPathRoot(stage), Path.GetPathRoot(Path.GetFullPath(target.DestinationPath)), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("事务拒绝跨卷移动：" + target.DestinationPath);
            }
            // 所有备份位于专用 Recovery 子树。一次验证整棵子树，避免逐对规范化数千个路径。
            string Prefix(string path) => Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string recovery = Prefix(RecoveryRoot);
            var destinations = new List<string>(Nodes.Count);
            foreach (var node in Nodes)
            {
                EmberTemplateTransaction.ValidatePathLinks(node.BackupPath);
                if (!Prefix(node.BackupPath).StartsWith(recovery, StringComparison.OrdinalIgnoreCase)
                    || Overlaps(node.Target.DestinationPath, RecoveryRoot) || Overlaps(node.Target.StagedPath, RecoveryRoot))
                    throw new IOException("事务备份足迹冲突：" + node.BackupPath);
                destinations.Add(Prefix(node.Target.DestinationPath));
            }
            // 带尾分隔符排序后，重复项或任一子路径必与其前缀相邻。
            destinations.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < destinations.Count; i++)
                if (destinations[i].StartsWith(destinations[i - 1], StringComparison.OrdinalIgnoreCase))
                    throw new IOException("物理目标重叠：" + destinations[i]);
        }

        [Serializable] private sealed class Receipt
        {
            public string strategy, stage, recovery, error, summary, cleanupStatus;
            public bool filesCommitted, rollbackAttempted, rollbackCompleted;
            public List<ReceiptNode> nodes = new List<ReceiptNode>();
            public List<ReceiptError> errors = new List<ReceiptError>();
            public List<string> createdParents;
        }
        [Serializable] private sealed class ReceiptError
        {
            public string type, message, stack, phase, path, moveSource, moveDestination;
            public int hresult, nativeCode, logical = -1, physical = -1, index, parentIndex;
        }
        private static void AddErrors(Exception error, List<ReceiptError> errors, int parent = -1)
        {
            int index = errors.Count;
            errors.Add(new ReceiptError { index = index, parentIndex = parent, type = error.GetType().FullName, message = error.Message,
                stack = error.StackTrace, hresult = error.HResult,
                nativeCode = ((uint)error.HResult & 0xffff0000u) == 0x80070000u ? error.HResult & 0xffff : -1,
                logical = error.Data["EmberLogicalIndex"] is int logical ? logical : -1,
                physical = error.Data["EmberPhysicalIndex"] is int physical ? physical : -1,
                phase = error.Data["EmberCommitPhase"] as string, path = error.Data["EmberCommitPath"] as string,
                moveSource = error.Data["EmberMoveSource"] as string, moveDestination = error.Data["EmberMoveDestination"] as string });
            if (error is AggregateException aggregate) foreach (var inner in aggregate.InnerExceptions) AddErrors(inner, errors, index);
            else if (error.InnerException != null) AddErrors(error.InnerException, errors, index);
        }
        [Serializable] private sealed class ReceiptNode
        {
            public int logical, physical;
            public string destination, staged, backup;
            public bool backupExists, stagedExists, destinationExists, backupCreated, newContentPlaced, newContentRemoved, backupRestored;
            public string[] oldRaw, expectedRaw, currentStagedRaw, currentDestinationRaw, currentBackupRaw;
            public string stagedReadError, destinationReadError, backupReadError;
        }

        private static string[] ObserveRaw(string path, out string error)
        {
            try { error = null; return EmberTemplateRawTree.Capture(path).Nodes.Select(p => p.Key + "\t" + p.Value).ToArray(); }
            catch (Exception ex) { error = ex.ToString(); return null; }
        }
        #endregion

        #region 外部方法
        internal static EmberTemplateCommitPlanner Build(IReadOnlyList<TemplateTransactionTarget> targets, EmberTemplateCommitOptions options)
        {
            if (options.Used) throw new InvalidOperationException("事务选项不能重复使用。");
            options.Used = true;
            if (options.DataTargetCount < 0 || options.DataTargetCount > targets.Count) throw new ArgumentOutOfRangeException(nameof(options.DataTargetCount));
            var plan = new EmberTemplateCommitPlanner(targets, options);
            for (int i = 0; i < targets.Count; i++)
            {
                EmberTemplateLoadProgress.Report("规划事务目标", i, targets.Count);
                plan._old.Add(EmberTemplateRawTree.Capture(targets[i].DestinationPath));
                plan._expected.Add(EmberTemplateRawTree.Capture(targets[i].StagedPath));
                var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string path in plan._old[i].Nodes.Keys) aliases.Add(path, path);
                var changedCase = plan._expected[i].Nodes.Keys.Where(p => aliases.TryGetValue(p, out string old) && old != p).ToArray();
                if (changedCase.Length != 0)
                {
                    plan._caseOnly.Add(i + ":CaseOnlyRequiresLegacyRootSwap:" + string.Join(",", changedCase));
                    plan.Add(i, "");
                }
                else if (i < options.DataTargetCount && options.Strategy == TemplateCommitStrategy.PreserveCommonDirectories) plan.Expand(i, "");
                else plan.Add(i, "");
            }
            EmberTemplateLoadProgress.Report("规划事务目标", targets.Count, targets.Count);
            plan.ValidateFootprints();
            plan.Hit(TemplateCommitPhase.Plan, -1, -1, options.StageRoot);
            // Hook / 外部写入不能在 guard 外冻结后绕过最终复核。
            for (int i = 0; i < targets.Count; i++)
            {
                EmberTemplateLoadProgress.Report("复核原件与暂存文件", i, targets.Count);
                if (i < options.DataTargetCount) plan._validateOriginalData?.Invoke(i, targets[i].DestinationPath);
                plan._old[i].Verify(targets[i].DestinationPath); plan._expected[i].Verify(targets[i].StagedPath);
            }
            EmberTemplateLoadProgress.Report("复核原件与暂存文件", targets.Count, targets.Count);
            int added = 0, deleted = 0, changed = 0, directoryNodes = 0;
            foreach (var node in plan.Nodes.Where(n => n.LogicalIndex < options.DataTargetCount))
            {
                node.OldTree.Nodes.TryGetValue("", out string oldRoot); node.NewTree.Nodes.TryGetValue("", out string newRoot);
                if (oldRoot == "D" || newRoot == "D") directoryNodes++;
                foreach (var old in node.OldTree.Nodes.Where(p => p.Value != "D"))
                {
                    if (!node.NewTree.Nodes.TryGetValue(old.Key, out string next) || next == "D") deleted++;
                    else if (next != old.Value) changed++;
                }
                foreach (var next in node.NewTree.Nodes.Where(p => p.Value != "D"))
                    if (!node.OldTree.Nodes.TryGetValue(next.Key, out string old) || old == "D") added++;
            }
            options.Summary = $"{options.Strategy} logical={targets.Count}, physical={plan.Nodes.Count}, commonDirectories={plan._commonDirectories}, skippedRawFiles={plan._skippedFiles}, dataFilesChanged={changed}, added={added}, deleted={deleted}, directoryNodes={directoryNodes}; " + string.Join("; ", plan._caseOnly);
            return plan;
        }

        internal void PrepareRecovery()
        {
            string path = RecoveryRoot;
            try
            {
                ValidateFootprints();
                Hit(TemplateCommitPhase.PrepareRecovery, -1, -1, path);
                D.CreateDirectory(RecoveryRoot);
                path = Path.Combine(RecoveryRoot, ".ember-owner");
                Hit(TemplateCommitPhase.PrepareRecovery, -1, -1, path);
                _lease = F.CreateNewLease(path);
                byte[] bytes = Encoding.UTF8.GetBytes(_token);
                _lease.Write(bytes, 0, bytes.Length); _lease.Flush(true); _owned = true;
            }
            catch (Exception error)
            {
                _options.RetainStage = true;
                Annotate(error, TemplateCommitPhase.PrepareRecovery, -1, -1, path);
                throw;
            }
        }

        internal void Hit(TemplateCommitPhase phase, int logical, int physical, string path)
        {
            try { _hook?.Invoke(phase, logical, physical, path); }
            catch (Exception error) { Annotate(error, phase, logical, physical, path); throw; }
        }

        internal static void Annotate(Exception error, TemplateCommitPhase phase, int logical, int physical, string path)
        {
            if (error.Data.Contains("EmberCommitPhase")) return;
            error.Data["EmberCommitPhase"] = phase.ToString(); error.Data["EmberLogicalIndex"] = logical;
            error.Data["EmberPhysicalIndex"] = physical; error.Data["EmberCommitPath"] = path;
        }

        internal void EnsureParent(string path, int logical, int physical)
        {
            string parent = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent) || D.Exists(parent)) return;
            try
            {
                EnsureParent(parent, logical, physical);
                EmberTemplateTransaction.ValidatePathLinks(parent);
                if (F.Exists(parent)) throw new IOException("父路径被文件占用：" + parent);
                // 仅清理由本次操作确实创建的父级；CreateParent hook 仍在记账之后。
                if (D.Exists(parent)) return;
                Hit(TemplateCommitPhase.BeforeCreateParent, logical, physical, parent);
                D.CreateDirectory(parent); _createdParents.Add(parent);
                Hit(TemplateCommitPhase.CreateParent, logical, physical, parent);
            }
            catch (Exception error)
            {
                Annotate(error, TemplateCommitPhase.CreateParent, logical, physical, parent);
                throw;
            }
        }

        internal void VerifyGroup(int index)
        {
            string path = _logical[index].DestinationPath;
            try
            {
                Hit(TemplateCommitPhase.Validate, index, -1, path);
                _expected[index].Verify(path);
                if (index < _options.DataTargetCount) _validateData?.Invoke(index, path);
            }
            catch (Exception error) { Annotate(error, TemplateCommitPhase.Validate, index, -1, path); throw; }
        }

        internal void VerifyAll(bool old)
        {
            for (int i = 0; i < _logical.Count; i++) (old ? _old[i] : _expected[i]).Verify(_logical[i].DestinationPath);
        }

        internal void RollbackParents()
        {
            var errors = new List<Exception>();
            for (int i = _createdParents.Count - 1; i >= 0; i--)
            {
                string path = _createdParents[i];
                if (path.StartsWith(RecoveryRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    EmberTemplateTransaction.ValidatePathLinks(path);
                    if (F.Exists(path)) throw new IOException("新建父目录被未知文件替换：" + path);
                    if (!D.Exists(path)) continue;
                    if (D.GetFileSystemEntries(path).Length != 0) throw new IOException("新建父目录含未知内容，保留：" + path);
                    D.Delete(path);
                }
                catch (Exception error) { errors.Add(error); }
            }
            if (errors.Count != 0) throw new AggregateException("父目录拓扑恢复不完整。", errors);
        }

        internal void Retain(Exception error)
        {
            _options.RetainStage = true;
            error.Data["EmberRetainStage"] = _options.StageRoot;
            error.Data["EmberRecoveryRoot"] = RecoveryRoot;
            _options.AttachResult(error);
            if (_receiptPath != null) { error.Data["EmberRecoveryReceipt"] = _receiptPath; return; }
            try
            {
                var receipt = new Receipt { strategy = _options.Strategy.ToString(), stage = _options.StageRoot, recovery = RecoveryRoot,
                    error = error.ToString(), summary = _options.Summary, createdParents = _createdParents,
                    filesCommitted = _options.FilesCommitted, rollbackAttempted = _options.RollbackAttempted,
                    rollbackCompleted = _options.RollbackCompleted, cleanupStatus = _options.CleanupStatus };
                AddErrors(error, receipt.errors);
                foreach (var node in Nodes) receipt.nodes.Add(new ReceiptNode
                {
                    logical = node.LogicalIndex, physical = node.PhysicalIndex, destination = node.Target.DestinationPath,
                    staged = node.Target.StagedPath, backup = node.BackupPath, backupExists = F.Exists(node.BackupPath) || D.Exists(node.BackupPath), backupCreated = node.BackupCreated, newContentPlaced = node.NewContentPlaced,
                    stagedExists = F.Exists(node.Target.StagedPath) || D.Exists(node.Target.StagedPath),
                    destinationExists = F.Exists(node.Target.DestinationPath) || D.Exists(node.Target.DestinationPath),
                    newContentRemoved = node.NewContentRemoved, backupRestored = node.BackupRestored,
                    oldRaw = node.OldTree.Nodes.Select(p => p.Key + "\t" + p.Value).ToArray(), expectedRaw = node.NewTree.Nodes.Select(p => p.Key + "\t" + p.Value).ToArray()
                });
                foreach (var node in receipt.nodes)
                {
                    node.currentStagedRaw = ObserveRaw(node.staged, out node.stagedReadError);
                    node.currentDestinationRaw = ObserveRaw(node.destination, out node.destinationReadError);
                    node.currentBackupRaw = ObserveRaw(node.backup, out node.backupReadError);
                }
                string path = Path.Combine(_options.StageRoot, "commit-recovery-" + _token + ".json");
                using var output = F.CreateNewLease(path);
                byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(receipt, true));
                output.Write(bytes, 0, bytes.Length); output.Flush(true);
                _receiptPath = path;
                _options.RecoveryReceiptPath = path;
                error.Data["EmberRecoveryReceipt"] = path;
            }
            catch (Exception receiptError)
            { _options.RecoveryReceiptError = receiptError; error.Data["EmberRecoveryReceiptError"] = receiptError; }
        }

        public void Dispose()
        {
            try
            {
                if (_options.RetainStage || !_owned) return;
                EmberTemplateTransaction.ValidateDirectorySafety(RecoveryRoot);
                string owner = Path.Combine(RecoveryRoot, ".ember-owner");
                using (var reader = new StreamReader(F.OpenRead(owner, FileShare.ReadWrite)))
                    if (reader.ReadToEnd() != _token) throw new IOException("Recovery 归属凭据不匹配：" + RecoveryRoot);
                if (D.GetFiles(RecoveryRoot, "*", SearchOption.AllDirectories).Any(p => p != owner))
                    throw new IOException("Recovery 含未清理或未知文件，保留：" + RecoveryRoot);
                var ownedParents = new HashSet<string>(_createdParents, StringComparer.Ordinal);
                if (D.GetDirectories(RecoveryRoot, "*", SearchOption.AllDirectories).Any(p => !ownedParents.Contains(p)))
                    throw new IOException("Recovery 含未知目录，保留：" + RecoveryRoot);
                _lease.Dispose(); _lease = null;
                EmberTemplateTransaction.CleanPath(RecoveryRoot);
            }
            finally { _lease?.Dispose(); _lease = null; }
        }
        #endregion
    }
}
