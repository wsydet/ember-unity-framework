// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.IO;
using File = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using System.Linq;

using Ember.Basic;

using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>Editor-only 文件事务：提交预先准备好的目录/文件，并在任一步失败时恢复全部目标。</summary>
    internal static class EmberTemplateTransaction
    {
        #region 内部参数

        private const string BackupSuffix = ".ember-backup~";
        private static int _commitActive;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        /// <summary>在独立暂存区应用父模板同步计划，并原子提交 Assets、ParentSnapshot 与 metadata。</summary>
        internal static TemplateInfo ApplyParentSync(ParentSyncTransactionRequest request)
        {
            ValidateParentSyncRequest(request);
            var applyModes = ResolveApplyModes(request.Plan, request.Resolutions);
            var verifyPointer = request.Plan.SnapshotContentHash == request.Plan.ParentContentHash &&
                EmberSceneMigration.Involved(request.ChildAssetsPath,request.Child)
                ? EmberProjectSetup.GuardPointerWrite(request.Child,request.Parent) : null;
            var templatesRoot = Directory.GetParent(request.ChildTemplateRoot)?.FullName
                ?? throw new InvalidOperationException("无法解析模板根目录。");
            var stageRoot = Path.Combine(
                templatesRoot,
                $".{request.Child.id}.sync-staging-{Guid.NewGuid():N}~");
            var stagedAssets = Path.Combine(stageRoot, "Assets");
            var stagedSnapshot = Path.Combine(stageRoot, "ParentSnapshot~", "Assets");
            var stagedMetadata = Path.Combine(stageRoot, "template.json");
            var commitOptions = EmberTemplateCommitOptions.ForWindows(stageRoot, 2);

            try
            {
                if (verifyPointer != null)
                {
                    if (request.VersionBumpField.HasValue || request.Resolutions?.Count > 0)
                        throw new InvalidOperationException("纯指针更新不得夹带升版或路径选择");
                    var pointer = EmberTemplateInheritanceEngine.Clone(request.Child);
                    pointer.parentVersion = request.Parent.version;
                    pointer.frameworkVersion = request.Parent.frameworkVersion;
                    WriteTemplateJson(stagedMetadata,pointer);
                    CommitPreparedTargets(new[] { new TemplateTransactionTarget(stagedMetadata,
                        Path.Combine(request.ChildTemplateRoot,"template.json")) },request.FaultInjector,beforeWrite:verifyPointer);
                    return pointer;
                }
                CopyDirectory(request.ChildAssetsPath, stagedAssets);
                ApplyChangesToStage(request, applyModes, stagedAssets);
                PruneEmptyDirectories(stagedAssets);
                Ember.UPMManager.Editor.EmberAISkillInstaller.ValidateTemplateSkillSource(stagedAssets);

                if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(
                        stagedAssets,
                        out var contentHash,
                        out var validationError))
                {
                    throw new InvalidOperationException(
                        $"同步结果未通过资源/.meta/GUID 校验：{validationError}");
                }

                bool contentChanged = !string.Equals(
                    contentHash,
                    request.Child.contentHash,
                    StringComparison.Ordinal);
                EmberSceneMigration.GuardParent(contentChanged || request.Plan.SnapshotContentHash != request.Plan.ParentContentHash, request.VersionBumpField.HasValue,
                    request.ParentAssetsPath, request.ChildAssetsPath, stagedAssets);
                if (contentChanged && !request.VersionBumpField.HasValue)
                {
                    throw new InvalidOperationException(
                        "父模板同步改变了派生模板内容，必须同时选择主/次/补丁 bump。");
                }

                CopyDirectory(request.ParentAssetsPath, stagedSnapshot);
                ValidateLiveAssets(
                    stagedSnapshot,
                    request.Parent.contentHash,
                    "暂存父模板基线");
                var updated = EmberTemplateInheritanceEngine.Clone(request.Child);
                updated.parentVersion = request.Parent.version;
                updated.parentContentHash = request.Parent.contentHash;
                updated.frameworkVersion = request.Parent.frameworkVersion;
                updated.contentHash = contentHash;
                if (request.VersionBumpField.HasValue)
                {
                    updated = EmberTemplateInheritanceEngine.BuildBumpedMetadata(
                        updated,
                        request.VersionBumpField.Value);
                    EmberProjectSetup.CheckSignedDefaults(stagedAssets, updated);
                }

                WriteTemplateJson(stagedMetadata, updated);
                ValidateLiveAssets(
                    request.ChildAssetsPath,
                    request.Plan.ChildContentHash,
                    "派生模板（提交前复核）");
                ValidateLiveAssets(
                    request.ParentAssetsPath,
                    request.Plan.ParentContentHash,
                    "父模板（提交前复核）");
                ValidateLiveAssets(
                    request.ParentSnapshotAssetsPath,
                    request.Plan.SnapshotContentHash,
                    "父模板基线（提交前复核）");
                if (commitOptions != null) commitOptions.ValidateOriginalData = (i, path) =>
                    ValidateLiveAssets(path, i == 0 ? request.Plan.ChildContentHash : request.Plan.SnapshotContentHash, "同步原始数据（guard 内）");
                if (commitOptions != null) commitOptions.ValidateData = (i, path) =>
                {
                    if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(path, out string actual, out string error)
                        || actual != (i == 0 ? contentHash : request.Parent.contentHash))
                        throw new IOException("同步落位资源/GUID/hash 验证失败：" + path + " " + error);
                };
                if (commitOptions != null) UnityEditor.AssetDatabase.DisallowAutoRefresh();
                try
                {
                    CommitPreparedTargets(
                        new[]
                        {
                            new TemplateTransactionTarget(
                                stagedAssets,
                                request.ChildAssetsPath),
                            new TemplateTransactionTarget(
                                stagedSnapshot,
                                request.ParentSnapshotAssetsPath),
                            new TemplateTransactionTarget(
                                stagedMetadata,
                                Path.Combine(request.ChildTemplateRoot, "template.json"))
                        },
                        request.FaultInjector, commitOptions);
                }
                finally { if (commitOptions != null) UnityEditor.AssetDatabase.AllowAutoRefresh(); }
                return updated;
            }
            finally
            {
                try
                {
                    if (commitOptions?.RetainStage != true) CleanPath(stageRoot);
                    else EmberDebug.LogWarning(LogTags.CoreEditor, "保留同步恢复现场：" + stageRoot);
                }
                catch (Exception error) { EmberDebug.LogWarning(LogTags.CoreEditor, $"暂存目录清理失败 [{stageRoot}]：{error}"); }
            }
        }

        /// <summary>递归复制完整目录树（包含空目录、.meta 与仅由 folderAsset .meta 表示的空目录）。</summary>
        internal static int CopyDirectory(string source, string destination, Action<string, string> copiedForTest = null)
        {
            ValidatePathLinks(source);
            ValidatePathLinks(destination);
            ValidateTreeLinks(source);
            ValidateTreeLinks(destination);
            if (!Directory.Exists(source))
                throw new DirectoryNotFoundException($"源目录不存在：{source}");

            CleanPath(destination);
            Directory.CreateDirectory(destination);
            foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                var relativePath = directory.Substring(source.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                Directory.CreateDirectory(Path.Combine(destination, relativePath));
            }

            int count = 0;
            var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
            string stage = EmberTemplateLoadProgress.IsActive ? "暂存 " + Path.GetFileName(source) : null;
            EmberTemplateLoadProgress.Report(stage, 0, files.Length);
            foreach (var file in files)
            {
                var relativePath = file.Substring(source.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var target = Path.Combine(destination, relativePath);
                var directory = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.Copy(file, target, true);
                count++;
                EmberTemplateLoadProgress.Report(stage, count, files.Length);
                copiedForTest?.Invoke(file, target);
            }

            MaterializeFolderMetadataDirectories(destination);
            return count;
        }

        /// <summary>
        /// 原子提交已准备目标。所有目标先改名为备份，再将 staged 内容落位；
        /// 任一步抛异常都会撤下新内容并逆序恢复全部备份。
        /// </summary>
        internal static void CommitPreparedTargets(
            IReadOnlyList<TemplateTransactionTarget> targets,
            Action<int> faultInjector = null,
            EmberTemplateCommitOptions options = null, Action beforeWrite = null)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _commitActive, 1, 0) != 0)
                throw new InvalidOperationException("模板事务正在提交，拒绝并发或嵌套提交。");
            try
            {
                // 先拒绝并发，再读取只允许主线程访问的 SessionState/项目门禁。
                Ember.UPMManager.Editor.EmberProjectOperationGate.EnsureAvailable();
                Ember.UPMManager.Editor.EmberProjectOperationGate.ValidateWriteInputs();
                CommitPreparedTargetsCore(targets, faultInjector, options, beforeWrite);
            }
            finally
            {
                System.Threading.Volatile.Write(ref _commitActive, 0);
                // 提交与回滚都可能改变正式身份、配置或模板父链。
                EmberEditorMetadataCache.Invalidate();
            }
        }

        private static void CommitPreparedTargetsCore(
            IReadOnlyList<TemplateTransactionTarget> targets, Action<int> faultInjector, EmberTemplateCommitOptions options, Action beforeWrite)
        {
            if (targets == null || targets.Count == 0)
                throw new ArgumentException("事务目标不能为空。", nameof(targets));
            EmberTemplateLoadProgress.Report("核对事务路径 · MCP 可能暂停");
            ValidateTargets(targets);
            EmberTemplateCommitPlanner plan;
            try { plan = options == null ? null : EmberTemplateCommitPlanner.Build(targets, options); }
            catch (Exception error)
            {
                if (options != null)
                {
                    EmberTemplateCommitPlanner.Annotate(error, TemplateCommitPhase.Plan, -1, -1, options.StageRoot);
                    if (options.RetainStage) error.Data["EmberRetainStage"] = options.StageRoot;
                }
                throw;
            }
            // 所有计划回调与外部门禁均已返回，尚未创建备份或移动正式文件。
            beforeWrite?.Invoke();
            var states = plan == null
                ? targets.Select((target, i) => new TemplateTransactionState(target, i)).ToList()
                : plan.Nodes.Select(node => new TemplateTransactionState(node.Target, node.LogicalIndex, node)).ToList();
            Exception primary = null;
            try
            {
                try
                {
                    EmberTemplateLoadProgress.Report("核对恢复路径");
                    plan?.PrepareRecovery();
                    int done = 0;
                    EmberTemplateLoadProgress.Report("备份原内容", done, states.Count);
                    foreach (var state in states)
                    {
                        var target = state.Target;
                        if (plan == null) EnsureParentDirectory(target.DestinationPath);
                        else
                        {
                            plan.EnsureParent(target.DestinationPath, state.LogicalIndex, state.PhysicalIndex);
                            plan.EnsureParent(state.BackupPath, state.LogicalIndex, state.PhysicalIndex);
                        }
                        ValidatePathLinks(target.DestinationPath);
                        ValidatePathLinks(state.BackupPath);
                        if (PathExists(state.BackupPath)) throw new IOException("事务备份已被占用，保留未知备份：" + state.BackupPath);
                        try
                        {
                            plan?.Hit(TemplateCommitPhase.BeforeBackup, state.LogicalIndex, state.PhysicalIndex, target.DestinationPath);
                            state.Node?.OldTree.Verify(target.DestinationPath);
                            if (PathExists(target.DestinationPath))
                            {
                                MovePath(target.DestinationPath, state.BackupPath);
                                state.BackupCreated = true;
                                if (state.Node != null) state.Node.BackupCreated = true;
                                state.Node?.OldTree.Verify(state.BackupPath);
                            }
                            EmberTemplateLoadProgress.Report("备份原内容", ++done, states.Count);
                            plan?.Hit(TemplateCommitPhase.AfterBackup, state.LogicalIndex, state.PhysicalIndex, target.DestinationPath);
                        }
                        catch (Exception error)
                        {
                            EmberTemplateCommitPlanner.Annotate(error, TemplateCommitPhase.BeforeBackup, state.LogicalIndex, state.PhysicalIndex, target.DestinationPath);
                            throw;
                        }
                    }
                    // 数据逻辑组在 metadata/editing 之前完成验证；所有组仍共用全部旧备份。
                    done = 0;
                    EmberTemplateLoadProgress.Report("写入新内容", done, states.Count);
                    for (int logical = 0; logical < targets.Count; logical++)
                    {
                        foreach (var state in states.Where(s => s.LogicalIndex == logical))
                        {
                            try
                            {
                                plan?.Hit(TemplateCommitPhase.BeforePlace, logical, state.PhysicalIndex, state.Target.DestinationPath);
                                state.Node?.NewTree.Verify(state.Target.StagedPath);
                                if (PathExists(state.Target.StagedPath))
                                {
                                    MovePath(state.Target.StagedPath, state.Target.DestinationPath);
                                    state.NewContentPlaced = true;
                                    if (state.Node != null) state.Node.NewContentPlaced = true;
                                }
                                EmberTemplateLoadProgress.Report("写入新内容", ++done, states.Count);
                                plan?.Hit(TemplateCommitPhase.AfterPlace, logical, state.PhysicalIndex, state.Target.DestinationPath);
                            }
                            catch (Exception error)
                            {
                                EmberTemplateCommitPlanner.Annotate(error, TemplateCommitPhase.BeforePlace, logical, state.PhysicalIndex, state.Target.DestinationPath);
                                throw;
                            }
                        }
                        plan?.VerifyGroup(logical);
                        faultInjector?.Invoke(logical);
                    }
                    EmberTemplateLoadProgress.Report("校验最终文件与身份");
                    plan?.VerifyAll(false);
                    try { options?.FinalValidation?.Invoke(); }
                    catch (Exception error)
                    {
                        EmberTemplateCommitPlanner.Annotate(error, TemplateCommitPhase.Validate, -1, -1, options.StageRoot);
                        throw;
                    }
                    if (options != null) { options.FilesCommitted = true; options.CleanupStatus = "pending"; }
                }
                catch (Exception commitError)
                {
                    primary = commitError;
                    if (options != null) options.RollbackAttempted = true;
                    try
                    {
                        EmberTemplateLoadProgress.Report("提交失败，正在回滚");
                        Rollback(states, plan);
                        commitError.Data["EmberRollbackCompleted"] = true;
                        if (options != null) { options.RollbackCompleted = true; options.CleanupStatus = "pending"; }
                    }
                    catch (Exception rollbackError)
                    {
                        primary = new IOException("模板提交与回滚均失败；请保留备份与暂存恢复资料。", new AggregateException(commitError, rollbackError));
                        primary.Data["EmberRollbackCompleted"] = false;
                        if (options != null) options.CleanupStatus = "recovery_required";
                        plan?.Retain(primary);
                        throw primary;
                    }
                    if (options?.RetainStage == true) plan?.Retain(commitError);
                    throw;
                }

                EmberTemplateLoadProgress.Report("文件已提交，清理备份");
                foreach (var state in states)
                {
                    if (!state.BackupCreated) continue;
                    try
                    {
                        plan?.Hit(TemplateCommitPhase.Cleanup, state.LogicalIndex, state.PhysicalIndex, state.BackupPath);
                        state.Node?.OldTree.Verify(state.BackupPath);
                        CleanPath(state.BackupPath);
                    }
                    catch (Exception error)
                    {
                        if (options != null) options.CleanupStatus = "pending";
                        if (plan != null) EmberTemplateCommitPlanner.Annotate(error, TemplateCommitPhase.Cleanup, state.LogicalIndex, state.PhysicalIndex, state.BackupPath);
                        plan?.Retain(error);
                        EmberDebug.LogWarning(LogTags.CoreEditor, $"模板已提交；事务备份清理失败，保留残留 [{state.BackupPath}]：{error}");
                        if (plan != null) break;
                    }
                }
                if (options != null) EmberDebug.Log(LogTags.CoreEditor, options.Summary);
            }
            finally
            {
                if (plan != null)
                {
                    try { plan.Dispose(); }
                    catch (Exception cleanup)
                    {
                        plan.Retain(cleanup);
                        if (primary != null) primary.Data["EmberStageCleanupException"] = cleanup;
                        EmberDebug.LogWarning(LogTags.CoreEditor, $"{(primary == null ? "模板已提交；" : "") }Recovery 清理待办，保留 [{options.StageRoot}]：{cleanup}");
                    }
                    if (!options.RetainStage) options.CleanupStatus = "completed";
                    if (primary != null) options.AttachResult(primary);
                }
            }
        }

        internal static void CleanPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            ValidateDirectorySafety(path);
            if (File.Exists(path))
            {
                File.Delete(path);
                return;
            }
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }

        internal static void WriteTemplateJson(string path, TemplateInfo info)
        {
            WriteJson(path, info);
        }

        internal static void WriteJson(string path, object value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            EnsureParentDirectory(path);
            File.WriteAllText(
                path,
                JsonUtility.ToJson(value, true),
                new System.Text.UTF8Encoding(false));
        }

        private static void ValidateParentSyncRequest(ParentSyncTransactionRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.Plan == null || request.Child == null || request.Parent == null)
                throw new InvalidOperationException("同步事务缺少计划或模板 metadata。");
            if (!request.Plan.IsEligible
                || request.Plan.Status != TemplateSyncStatus.ParentChanged)
                throw new InvalidOperationException("同步计划当前不可应用，请重新计算 dry-run。");
            if (!string.Equals(request.Plan.TemplateId, request.Child.id, StringComparison.Ordinal)
                || !string.Equals(request.Plan.ParentId, request.Parent.id, StringComparison.Ordinal))
                throw new InvalidOperationException("同步计划与目标模板不一致。");
            if (!string.Equals(
                    request.Plan.SnapshotContentHash,
                    request.Child.parentContentHash,
                    StringComparison.Ordinal)
                || !string.Equals(
                    request.Plan.ParentContentHash,
                    request.Parent.contentHash,
                    StringComparison.Ordinal)
                || !string.Equals(
                    request.Plan.ChildContentHash,
                    request.Child.contentHash,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException("同步计划与当前模板 metadata hash 不一致，请重新计算 dry-run。");
            }

            if (string.IsNullOrWhiteSpace(request.ChildTemplateRoot)
                || string.IsNullOrWhiteSpace(request.ChildAssetsPath)
                || string.IsNullOrWhiteSpace(request.ParentAssetsPath)
                || string.IsNullOrWhiteSpace(request.ParentSnapshotAssetsPath))
                throw new InvalidOperationException("同步事务路径不能为空。");

            ValidateLiveAssets(
                request.ChildAssetsPath,
                request.Plan.ChildContentHash,
                "派生模板");
            ValidateLiveAssets(
                request.ParentAssetsPath,
                request.Plan.ParentContentHash,
                "父模板");
            ValidateLiveAssets(
                request.ParentSnapshotAssetsPath,
                request.Plan.SnapshotContentHash,
                "父模板基线");

            var currentFilePlan = new TemplateSyncPlan(
                request.Plan.TemplateId,
                request.Plan.ParentId,
                TemplateSyncStatus.ParentChanged,
                null,
                request.Plan.SnapshotContentHash,
                request.Plan.ParentContentHash,
                request.Plan.ChildContentHash,
                EmberTemplateInheritanceEngine.IsFrameworkOnlySync(request.Child, request.Parent,
                    request.Plan.SnapshotContentHash, request.Plan.ParentContentHash)
                    ? new List<TemplateChange>()
                    : EmberTemplateInheritanceEngine.BuildThreeWayChanges(
                        request.ParentSnapshotAssetsPath,
                        request.ParentAssetsPath,
                        request.ChildAssetsPath),
                true);
            if (!EmberTemplateSceneMergePlanner.TryValidatePreviewPlan(
                    request.Plan,
                    currentFilePlan,
                    out var planError))
            {
                throw new InvalidOperationException(
                    "同步计划已过期；事务 stage 前的文件级复核失败。"
                    + (string.IsNullOrEmpty(planError) ? string.Empty : " " + planError));
            }
        }

        private static void ValidateLiveAssets(
            string assetsPath,
            string expectedHash,
            string label)
        {
            if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(
                    assetsPath,
                    out var liveHash,
                    out var validationError))
            {
                throw new InvalidOperationException(
                    $"{label}未通过资源/.meta/GUID 校验：{validationError}");
            }
            if (!string.Equals(liveHash, expectedHash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{label}内容已变化，不能应用旧同步计划；请重新计算 dry-run。");
            }
        }

        private static Dictionary<string, TemplateChangeApplyMode> ResolveApplyModes(
            TemplateSyncPlan plan,
            IReadOnlyDictionary<string, TemplateConflictChoice> resolutions)
        {
            var result = new Dictionary<string, TemplateChangeApplyMode>(StringComparer.Ordinal);
            foreach (var change in plan.Changes)
            {
                if (!change.IsConflict)
                {
                    if (!change.ApplyMode.HasValue)
                    {
                        throw new InvalidOperationException(
                            $"同步单元缺少应用模式：{change.UnitPath}");
                    }
                    result.Add(change.UnitPath, change.ApplyMode.Value);
                    continue;
                }

                if (resolutions == null
                    || !resolutions.TryGetValue(change.UnitPath, out var choice)
                    || (choice != TemplateConflictChoice.KeepChild
                        && choice != TemplateConflictChoice.AcceptParent))
                {
                    throw new InvalidOperationException(
                        $"同步仍有未解决冲突：{change.UnitPath}");
                }
                result.Add(
                    change.UnitPath,
                    choice == TemplateConflictChoice.AcceptParent
                        ? TemplateChangeApplyMode.AcceptParent
                        : TemplateChangeApplyMode.KeepChild);
            }
            return result;
        }

        private static void ApplyChangesToStage(
            ParentSyncTransactionRequest request,
            Dictionary<string, TemplateChangeApplyMode> applyModes,
            string stagedAssets)
        {
            foreach (var change in request.Plan.Changes)
            {
                var applyMode = applyModes[change.UnitPath];
                if (applyMode == TemplateChangeApplyMode.KeepChild) continue;
                if (applyMode == TemplateChangeApplyMode.SemanticMerge)
                {
                    ApplySemanticMergeToStage(request, change, stagedAssets);
                    continue;
                }

                ApplyParentChangeToStage(request, change, stagedAssets);
            }
        }

        private static void ApplyParentChangeToStage(
            ParentSyncTransactionRequest request,
            TemplateChange change,
            string stagedAssets)
        {
            bool parentUnitIsDirectory = false;
            if (change.UnitKind == TemplateChangeUnitKind.PathTypeConflict)
            {
                parentUnitIsDirectory = Directory.Exists(CombineRelativePath(
                    request.ParentAssetsPath,
                    change.UnitPath));
                PreparePathTypeForParent(
                    stagedAssets,
                    request.ParentAssetsPath,
                    change.UnitPath);
            }

            foreach (var file in change.Files)
            {
                // 目录本身不是物理文件；PathTypeConflict 单元中的同路径“文件缺失”
                // 不能把刚建立的父目录再次删除。
                if (parentUnitIsDirectory
                    && string.Equals(
                        file.RelativePath,
                        change.UnitPath,
                        StringComparison.Ordinal))
                    continue;

                var stagedPath = CombineRelativePath(stagedAssets, file.RelativePath);
                if (!file.ParentExists)
                {
                    CleanPath(stagedPath);
                    continue;
                }

                var parentPath = CombineRelativePath(
                    request.ParentAssetsPath,
                    file.RelativePath);
                EnsureParentDirectory(stagedPath);
                File.Copy(parentPath, stagedPath, true);
            }

            if (change.UnitKind == TemplateChangeUnitKind.DirectoryMetadata)
            {
                var parentDirectory = CombineRelativePath(
                    request.ParentAssetsPath,
                    change.UnitPath);
                var stagedDirectory = CombineRelativePath(stagedAssets, change.UnitPath);
                if (Directory.Exists(parentDirectory))
                    Directory.CreateDirectory(stagedDirectory);
            }
        }

        private static void ApplySemanticMergeToStage(
            ParentSyncTransactionRequest request,
            TemplateChange change,
            string stagedAssets)
        {
            var preview = change.SceneMergePreview
                ?? throw new InvalidOperationException(
                    $"场景语义同步缺少 dry-run 指纹：{change.UnitPath}");
            ValidateSemanticInputHashes(request, change);
            var mergeResult = request.YamlMerge.Merge(
                CombineRelativePath(request.ParentSnapshotAssetsPath, change.UnitPath),
                CombineRelativePath(request.ParentAssetsPath, change.UnitPath),
                CombineRelativePath(request.ChildAssetsPath, change.UnitPath));
            if (!mergeResult.IsSuccess)
            {
                throw new InvalidOperationException(
                    $"场景 [{change.UnitPath}] 在事务 stage 中无法重新语义合并："
                    + (mergeResult.FailureReason ?? mergeResult.Status.ToString()));
            }
            ValidateSemanticInputHashes(request, change);

            if (!string.Equals(
                    mergeResult.ToolVersion,
                    preview.ToolVersion,
                    StringComparison.Ordinal)
                || !string.Equals(
                    mergeResult.RulesHash,
                    preview.RulesHash,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"场景 [{change.UnitPath}] 的 UnityYAMLMerge 工具或规则已变化，请重新预览。");
            }

            if (mergeResult.MergedBytes == null
                || !string.Equals(
                    mergeResult.MergedHash,
                    preview.MergedHash,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"场景 [{change.UnitPath}] 的 stage 合并结果 hash 与 dry-run 不一致，请重新预览。");
            }

            var stagedScenePath = CombineRelativePath(stagedAssets, change.UnitPath);
            EnsureParentDirectory(stagedScenePath);
            File.WriteAllBytes(stagedScenePath, mergeResult.MergedBytes);
            if (!string.Equals(
                    Ember.UPMManager.Editor.EmberTemplateFileSystem.RawMD5(stagedScenePath),
                    preview.MergedHash,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"场景 [{change.UnitPath}] 写入 stage 后的结果 hash 校验失败。");
            }

            TemplateFileChange metaFile = null;
            foreach (var file in change.Files)
            {
                if (string.Equals(
                        file.RelativePath,
                        change.UnitPath + ".meta",
                        StringComparison.Ordinal))
                {
                    metaFile = file;
                    break;
                }
            }

            var stagedMetaPath = stagedScenePath + ".meta";
            if (metaFile == null
                || !metaFile.ChildExists
                || !File.Exists(stagedMetaPath)
                || !string.Equals(
                    Ember.UPMManager.Editor.EmberTemplateFileSystem.RawMD5(stagedMetaPath),
                    metaFile.ChildHash,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"场景 [{change.UnitPath}] 的 .meta 在 stage 中发生变化，事务已中止。");
            }
        }

        private static void ValidateSemanticInputHashes(
            ParentSyncTransactionRequest request,
            TemplateChange change)
        {
            foreach (var file in change.Files)
            {
                ValidateSemanticInputHash(
                    request.ParentSnapshotAssetsPath,
                    file.RelativePath,
                    file.OldHash,
                    "O");
                ValidateSemanticInputHash(
                    request.ParentAssetsPath,
                    file.RelativePath,
                    file.ParentHash,
                    "N");
                ValidateSemanticInputHash(
                    request.ChildAssetsPath,
                    file.RelativePath,
                    file.ChildHash,
                    "C");
            }
        }

        private static void ValidateSemanticInputHash(
            string root,
            string relativePath,
            string expectedHash,
            string label)
        {
            var path = CombineRelativePath(root, relativePath);
            if (string.IsNullOrEmpty(expectedHash)
                || !File.Exists(path)
                || !string.Equals(
                    Ember.UPMManager.Editor.EmberTemplateFileSystem.RawMD5(path),
                    expectedHash,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"场景语义合并输入 {label} [{relativePath}] 的 hash 已变化，请重新预览。");
            }
        }

        private static void PreparePathTypeForParent(
            string stagedAssets,
            string parentAssets,
            string unitPath)
        {
            var parentPath = CombineRelativePath(parentAssets, unitPath);
            var stagedPath = CombineRelativePath(stagedAssets, unitPath);
            if (File.Exists(parentPath) && Directory.Exists(stagedPath))
                Directory.Delete(stagedPath, true);
            else if (Directory.Exists(parentPath) && File.Exists(stagedPath))
                File.Delete(stagedPath);

            if (Directory.Exists(parentPath) && !Directory.Exists(stagedPath))
                Directory.CreateDirectory(stagedPath);
        }

        private static string CombineRelativePath(string root, string relativePath)
        {
            return Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        private static void PruneEmptyDirectories(string root)
        {
            var directories = Directory.GetDirectories(root, "*", SearchOption.AllDirectories);
            Array.Sort(directories, (left, right) => right.Length.CompareTo(left.Length));
            foreach (var directory in directories)
            {
                if (Directory.GetFileSystemEntries(directory).Length == 0
                    && !File.Exists(directory + ".meta"))
                    Directory.Delete(directory);
            }
        }

        private static void ValidateTargets(IReadOnlyList<TemplateTransactionTarget> targets)
        {
            var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var target in targets)
            {
                if (target == null
                    || string.IsNullOrWhiteSpace(target.StagedPath)
                    || string.IsNullOrWhiteSpace(target.DestinationPath))
                {
                    throw new InvalidOperationException("事务目标路径不能为空。");
                }

                var destination = Path.GetFullPath(target.DestinationPath);
                ValidatePathLinks(destination);
                ValidatePathLinks(target.StagedPath);
                ValidatePathLinks(destination + BackupSuffix);
                ValidateTreeLinks(destination);
                ValidateTreeLinks(target.StagedPath);
                if (destinations.Any(existing => destination.StartsWith(existing + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || existing.StartsWith(destination + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("事务目标不能互相包含：" + destination);
                if (!destinations.Add(destination))
                    throw new InvalidOperationException($"事务目标重复：{destination}");

                if (!target.AllowMissingStage && !PathExists(target.StagedPath))
                    throw new InvalidOperationException($"事务暂存内容不存在：{target.StagedPath}");

                var backup = destination + BackupSuffix;
                if (PathExists(backup))
                {
                    throw new InvalidOperationException(
                        $"事务备份已存在，请先人工确认并处理：{backup}");
                }
            }
        }

        // 只并行相互独立的只读工作。按原顺序合并，保持首个异常的类型和堆栈。
        internal static IEnumerable<T> ReadOrdered<T>(int count, Func<int, T> read)
        {
            var results = new T[count];
            var errors = new Exception[count];
            System.Threading.Tasks.Parallel.For(0, count,
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
                {
                    try { results[i] = read(i); }
                    catch (Exception error) { errors[i] = error; }
                });
            for (int i = 0; i < count; i++)
            {
                if (errors[i] != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[i]).Throw();
                yield return results[i];
            }
        }

        internal static void ValidatePathLinks(string path)
        {
            string full = Path.GetFullPath(path);
#if UNITY_EDITOR_WIN
            if (File.TryValidateLocalLinks(full)) return;
#endif
            for (string current = full; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                FileAttributes attributes;
                try { attributes = File.GetAttributes(current); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("模板事务拒绝符号链接/junction：" + current);
            }
        }

        internal static void ValidateDirectorySafety(string path)
        {
            ValidatePathLinks(path);
            ValidateTreeLinks(path);
        }

        private static void ValidateTreeLinks(string path)
        {
            if (!Directory.Exists(path)) return;
            foreach (var entry in Directory.InspectEntries(path))
            {
                if ((entry.attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("模板内容不能含符号链接/junction：" + entry.path);
                if ((entry.attributes & FileAttributes.Directory) != 0) ValidateTreeLinks(entry.path);
            }
        }

        private static void Rollback(List<TemplateTransactionState> states, EmberTemplateCommitPlanner plan = null)
        {
            var rollbackErrors = new List<Exception>();
            for (int i = states.Count - 1; i >= 0; i--)
            {
                var state = states[i];
                try
                {
                    plan?.Hit(TemplateCommitPhase.Rollback, state.LogicalIndex, state.PhysicalIndex, state.Target.DestinationPath);
                    if (state.NewContentPlaced)
                    {
                        state.Node?.NewTree.Verify(state.Target.DestinationPath);
                        if (PathExists(state.Target.DestinationPath)) CleanPath(state.Target.DestinationPath);
                        if (state.Node != null) state.Node.NewContentRemoved = true;
                    }
                    if (state.BackupCreated)
                    {
                        if (plan != null && PathExists(state.Target.DestinationPath))
                            throw new IOException("恢复目标含未知内容，保留：" + state.Target.DestinationPath);
                        state.Node?.OldTree.Verify(state.BackupPath);
                        if (PathExists(state.BackupPath)) RestoreBackup(state.BackupPath, state.Target.DestinationPath);
                        if (state.Node != null) state.Node.BackupRestored = true;
                    }
                }
                catch (Exception ex)
                {
                    if (plan != null) EmberTemplateCommitPlanner.Annotate(ex, TemplateCommitPhase.Rollback, state.LogicalIndex, state.PhysicalIndex, state.Target.DestinationPath);
                    rollbackErrors.Add(new IOException($"恢复失败，目标 [{state.Target.DestinationPath}]，备份 [{state.BackupPath}]；请保留相关文件。", ex));
                }
            }

            if (plan != null)
            {
                try { plan.RollbackParents(); } catch (Exception error) { rollbackErrors.Add(error); }
                try { plan.VerifyAll(true); } catch (Exception error) { rollbackErrors.Add(error); }
            }
            if (rollbackErrors.Count != 0)
            {
                throw new IOException(
                    "模板事务失败，且自动回滚未能完整恢复；请保留 *.ember-backup~ 并人工检查。",
                    new AggregateException(rollbackErrors));
            }
        }

        private static bool PathExists(string path)
        {
            return File.Exists(path) || Directory.Exists(path);
        }

        /// <summary>只对 Windows 回滚目录的短暂占用作两次有界重试；每次仍验证备份及空目标。</summary>
        internal static void RestoreBackup(string source, string destination,
            Action<string, string> move = null, Action<int> wait = null)
        {
            move ??= MovePath;
            wait ??= System.Threading.Thread.Sleep;
            if (Application.platform != RuntimePlatform.WindowsEditor || !Directory.Exists(source))
            {
                move(source, destination);
                return;
            }
            var expected = EmberTemplateRawTree.Capture(source);
            for (int attempt = 0; ; attempt++)
            {
                expected.Verify(source);
                ValidatePathLinks(destination);
                if (PathExists(destination)) throw new IOException("恢复目标含未知内容，保留：" + destination);
                try { move(source, destination); }
                catch (IOException error) when (attempt < 2
                    && (error.HResult == unchecked((int)0x80070005)
                        || error.HResult == unchecked((int)0x80070020)
                        || error.HResult == unchecked((int)0x80070021)))
                {
                    // 不删除占位、不改 ACL、不回退为复制；下一次尝试前重新核对完整物理树。
                    wait(attempt == 0 ? 25 : 75);
                    continue;
                }
                expected.Verify(destination);
                return;
            }
        }

        private static void MovePath(string source, string destination)
        {
            try
            {
                if (File.Exists(source))
                {
                    File.Move(source, destination);
                    return;
                }
                if (Directory.Exists(source))
                {
                    Directory.Move(source, destination);
                    return;
                }
                throw new FileNotFoundException($"待移动路径不存在：{source}", source);
            }
            catch (Exception error)
            {
                error.Data["EmberMoveSource"] = source;
                error.Data["EmberMoveDestination"] = destination;
                throw;
            }
        }

        private static void EnsureParentDirectory(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);
        }

        private static void MaterializeFolderMetadataDirectories(string root)
        {
            foreach (var metaPath in Directory.GetFiles(root, "*.meta", SearchOption.AllDirectories))
            {
                if (!metaPath.EndsWith(".meta", StringComparison.Ordinal) ||
                    !File.ReadLines(metaPath).Any(EmberTemplateInheritanceEngine.IsFolderMetadataLine)) continue;

                var directoryPath = metaPath.Substring(0, metaPath.Length - ".meta".Length);
                if (!File.Exists(directoryPath) && !Directory.Exists(directoryPath))
                    Directory.CreateDirectory(directoryPath);
            }
        }

        private sealed class TemplateTransactionState
        {
            #region 内部参数

            internal TemplateTransactionTarget Target { get; }
            internal string BackupPath { get; }
            internal int LogicalIndex { get; }
            internal int PhysicalIndex => Node?.PhysicalIndex ?? LogicalIndex;
            internal EmberTemplateCommitNode Node { get; }
            internal bool BackupCreated { get; set; }
            internal bool NewContentPlaced { get; set; }

            #endregion

            // --------------------------------------------------------

            #region 外部方法

            internal TemplateTransactionState(TemplateTransactionTarget target, int logicalIndex, EmberTemplateCommitNode node = null)
            {
                Target = target;
                LogicalIndex = logicalIndex;
                Node = node;
                BackupPath = node?.BackupPath ?? Path.GetFullPath(target.DestinationPath) + BackupSuffix;
            }

            #endregion
        }

        #endregion
    }

    /// <summary>父模板同步事务所需的完整、已复核输入。</summary>
    internal sealed class ParentSyncTransactionRequest
    {
        #region 内部参数

        internal TemplateSyncPlan Plan { get; }
        internal TemplateInfo Child { get; }
        internal TemplateInfo Parent { get; }
        internal string ChildTemplateRoot { get; }
        internal string ChildAssetsPath { get; }
        internal string ParentAssetsPath { get; }
        internal string ParentSnapshotAssetsPath { get; }
        internal IReadOnlyDictionary<string, TemplateConflictChoice> Resolutions { get; }
        internal int? VersionBumpField { get; }
        internal Action<int> FaultInjector { get; }
        internal EmberUnityYamlMerge YamlMerge { get; }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal ParentSyncTransactionRequest(
            TemplateSyncPlan plan,
            TemplateInfo child,
            TemplateInfo parent,
            string childTemplateRoot,
            string childAssetsPath,
            string parentAssetsPath,
            string parentSnapshotAssetsPath,
            IReadOnlyDictionary<string, TemplateConflictChoice> resolutions,
            int? versionBumpField,
            Action<int> faultInjector = null,
            EmberUnityYamlMerge yamlMerge = null)
        {
            Plan = plan;
            Child = child;
            Parent = parent;
            ChildTemplateRoot = childTemplateRoot;
            ChildAssetsPath = childAssetsPath;
            ParentAssetsPath = parentAssetsPath;
            ParentSnapshotAssetsPath = parentSnapshotAssetsPath;
            Resolutions = resolutions;
            VersionBumpField = versionBumpField;
            FaultInjector = faultInjector;
            YamlMerge = yamlMerge ?? new EmberUnityYamlMerge();
        }

        #endregion
    }

    /// <summary>一个已准备好的事务落位目标。</summary>
    internal sealed class TemplateTransactionTarget
    {
        #region 内部参数

        internal string StagedPath { get; }
        internal string DestinationPath { get; }
        internal bool AllowMissingStage { get; }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal TemplateTransactionTarget(
            string stagedPath,
            string destinationPath,
            bool allowMissingStage = false)
        {
            StagedPath = stagedPath;
            DestinationPath = destinationPath;
            AllowMissingStage = allowMissingStage;
        }

        #endregion
    }
}
