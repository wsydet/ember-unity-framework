// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using File = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using System.Text;
using System.Text.RegularExpressions;
using Ember.Basic;

namespace Ember.Core.Editor
{
    /// <summary>模板继承的纯目录与元数据引擎；不访问 AssetDatabase，不执行模板写入。</summary>
    internal static class EmberTemplateInheritanceEngine
    {
        #region 内部参数

        internal const int CurrentSchemaVersion = 2;

        /// <summary>结构变化提示中最多列出的样本数。</summary>
        private const int MaxSealSamples = 5;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        /// <summary>
        /// 计算 Assets 完整树 hash：包含 .meta，路径统一为 / 并按 ordinal 排序，
        /// 单文件复用 CryptographyUtils.GetMD5File，最终序列复用 CryptographyUtils.GetMD5。
        /// </summary>
        internal static string ComputeTemplateContentHash(string assetsPath)
        {
            return CaptureDirectory(assetsPath).ContentHash;
        }

        /// <summary>计算模板文件内容 hash；算法由 <see cref="EmberContentHash"/> 统一实现（v1 冻结）。</summary>
        internal static string ComputeTemplateFileContentHash(string path)
        {
            return ComputeTemplateFileContentHash(path, File.ReadAllBytes(path));
        }

        /// <summary>计算内存中的模板文件内容 hash；用于只读预览和部署后比较。</summary>
        internal static string ComputeTemplateFileContentHash(string path, byte[] bytes)
        {
            return EmberContentHash.ComputeFile(path, bytes, EmberContentHash.CurrentVersion);
        }

        /// <summary>构建 schema v1 → v2 的只读迁移计划，不修改传入对象或磁盘。</summary>
        internal static TemplateMetadataMigrationPlan BuildMetadataMigrationPlan(
            TemplateInfo source,
            string assetsPath)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var sourceCopy = Clone(source);
            var snapshot = CaptureDirectory(assetsPath);
            var contentHash = snapshot.ContentHash;

            if (source.schemaVersion > CurrentSchemaVersion)
            {
                return new TemplateMetadataMigrationPlan(
                    sourceCopy,
                    null,
                    contentHash,
                    false,
                    false,
                    $"模板 [{source.id}] 使用了更高版本的 metadata schema v{source.schemaVersion}，当前仅支持 v{CurrentSchemaVersion}。");
            }

            if (source.schemaVersion == CurrentSchemaVersion)
            {
                return new TemplateMetadataMigrationPlan(
                    sourceCopy,
                    Clone(source),
                    contentHash,
                    false,
                    false,
                    null);
            }

            if (!string.IsNullOrEmpty(source.parentId))
            {
                return new TemplateMetadataMigrationPlan(
                    sourceCopy,
                    null,
                    contentHash,
                    true,
                    false,
                    $"旧模板 [{source.id}] 已带 parentId，无法安全猜测父模板基线，请人工迁移。");
            }

            if (!TryValidateAssetMetadata(snapshot, out var validationError))
            {
                return new TemplateMetadataMigrationPlan(
                    sourceCopy,
                    null,
                    contentHash,
                    true,
                    false,
                    $"模板 [{source.id}] 资产 metadata 无效：{validationError}");
            }

            var migrated = Clone(source);
            migrated.schemaVersion = CurrentSchemaVersion;
            migrated.parentId = string.Empty;
            migrated.parentVersion = string.Empty;
            migrated.parentContentHash = string.Empty;
            migrated.contentHash = contentHash;
            migrated.versionedContentHash = contentHash;

            return new TemplateMetadataMigrationPlan(
                sourceCopy,
                migrated,
                contentHash,
                true,
                true,
                null);
        }

        /// <summary>普通保存后的 metadata：只更新描述与 contentHash，不隐式变更版本或框架声明。</summary>
        internal static TemplateInfo BuildSavedMetadata(
            TemplateInfo source,
            string displayName,
            string description,
            string contentHash)
        {
            EnsureSchemaV2(source);
            if (string.IsNullOrEmpty(contentHash))
                throw new ArgumentException("模板内容 hash 不能为空。", nameof(contentHash));

            var saved = Clone(source);
            saved.displayName = string.IsNullOrEmpty(displayName) ? source.id : displayName;
            saved.description = description ?? string.Empty;
            saved.contentHash = contentHash;
            return saved;
        }

        /// <summary>模板版本字段 +1，并把当前 contentHash 封存为 versionedContentHash。</summary>
        internal static TemplateInfo BuildBumpedMetadata(TemplateInfo source, int field)
        {
            EnsureSchemaV2(source);
            var version = ParseVersion(source.version);
            switch (field)
            {
                case 0:
                    version[0]++;
                    version[1] = 0;
                    version[2] = 0;
                    break;
                case 1:
                    version[1]++;
                    version[2] = 0;
                    break;
                case 2:
                    version[2]++;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(field));
            }

            return BuildVersionedMetadata(
                source,
                $"{version[0]}.{version[1]}.{version[2]}");
        }

        /// <summary>设置显式模板版本，并把当前 contentHash 封存为 versionedContentHash。</summary>
        internal static TemplateInfo BuildVersionedMetadata(TemplateInfo source, string version)
        {
            EnsureSchemaV2(source);
            if (string.IsNullOrEmpty(source.contentHash))
                throw new InvalidOperationException($"模板 [{source.id}] 缺少 contentHash，请先保存模板内容。");
            if (string.Equals(source.version, version, StringComparison.Ordinal)
                && !string.Equals(source.contentHash, source.versionedContentHash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"模板 [{source.id}] 有未版本化内容，不能用相同版本号封存；请选择主/次/补丁 bump。");
            }

            var versioned = Clone(source);
            versioned.version = version;
            versioned.versionedContentHash = source.contentHash;
            versioned.structureDraftHash = null;
            versioned.structureDefaultsSource = null;
            return versioned;
        }

        /// <summary>根/独立模板显式声明框架版本；派生模板只能在父子同步成功后继承声明。</summary>
        internal static TemplateInfo BuildFrameworkDeclaration(TemplateInfo source, string frameworkVersion)
        {
            EnsureSchemaV2(source);
            if (!string.IsNullOrEmpty(source.parentId))
                throw new InvalidOperationException(
                    $"派生模板 [{source.id}] 不能单独声明框架版本；请先同步父模板。");
            if (!string.Equals(source.contentHash, source.versionedContentHash, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"模板 [{source.id}] 有未版本化内容，请先 bump 模板版本再声明框架兼容性。");

            var declared = Clone(source);
            declared.frameworkVersion = frameworkVersion;
            return declared;
        }

        /// <summary>
        /// 封存前的结构变化检查（§5.10）：对比上一份 seal-manifest 与当前树的路径集合与 GUID。
        /// 只覆盖受管五根的路径与身份，内容变化放行；首次封存只生成清单、不做对比。
        /// 阻断条件：补丁位封存 + 路径/身份变化 + 无覆盖本次版本的迁移声明（EMB-2113）。
        /// </summary>
        internal static TemplateSealCheck ValidateSealStructureChange(
            TemplateInfo original,
            TemplateInfo updated,
            string templateRoot,
            string assetsPath, string sceneMigrationJson = null)
        {
            if (original == null) throw new ArgumentNullException(nameof(original));
            if (updated == null) throw new ArgumentNullException(nameof(updated));
            if (string.IsNullOrEmpty(templateRoot)) throw new ArgumentNullException(nameof(templateRoot));

            // 当前树必须与即将封存的 contentHash 一致；不一致要冒泡成真实错误，不能静默放过。
            var current = EmberTemplateBaseline.Capture(assetsPath, updated);
            var previous = EmberTemplateBaseline.ReadSeal(templateRoot, out string sealError);

            int added = 0, removed = 0, guidChanges = 0;
            var samples = new List<string>();
            bool hasComparison = previous?.files != null;
            if (hasComparison)
            {
                var previousFiles = new Dictionary<string, EmberTemplateBaselineFile>(StringComparer.Ordinal);
                foreach (var file in previous.files)
                    if (file != null && !string.IsNullOrEmpty(file.path)) previousFiles[file.path] = file;
                var currentFiles = new Dictionary<string, EmberTemplateBaselineFile>(StringComparer.Ordinal);
                foreach (var file in current.files)
                    if (file != null && !string.IsNullOrEmpty(file.path)) currentFiles[file.path] = file;

                foreach (var pair in currentFiles)
                {
                    if (!previousFiles.TryGetValue(pair.Key, out var oldEntry))
                    {
                        added++;
                        AddSealSample(samples, "新增：" + pair.Key);
                        continue;
                    }
                    if (string.Equals(oldEntry.guid, pair.Value.guid, StringComparison.OrdinalIgnoreCase))
                        continue;
                    guidChanges++;
                    AddSealSample(samples, "GUID 变化：" + pair.Key + "（"
                        + (oldEntry.guid ?? "<无>") + " → " + (pair.Value.guid ?? "<无>") + "）");
                }

                foreach (var path in previousFiles.Keys)
                {
                    if (currentFiles.ContainsKey(path)) continue;
                    removed++;
                    AddSealSample(samples, "删除：" + path);
                }
            }

            bool patchLevel = IsPatchLevelVersion(original.version, updated.version);
            bool migrationDeclared = HasMigrationCovering(updated, original.version, updated.version);
            int structural = added + removed + guidChanges;
            bool blocked = hasComparison && patchLevel && structural > 0 && !migrationDeclared;
            TemplateMigrationDeclaration candidate = null;
            string reason = null;
            string[] paths = Array.Empty<string>();
            if (EmberSceneMigration.Involved(assetsPath, updated) ||
                !string.IsNullOrEmpty(original.parentId) && File.Exists(Path.Combine(templateRoot,"template.json")) &&
                Path.GetFullPath(assetsPath) == Path.GetFullPath(EmberProjectSetup.GetTemplateAssetsPath(original.id)) &&
                EmberProjectSetup.GuardDerivedStored(original) != null ||
                previous?.files?.Any(f => f.path == EmberSceneMigration.Manifest) == true ||
                !string.IsNullOrEmpty(sceneMigrationJson))
            {
                migrationDeclared = false;
                try
                {
                    if (previous == null || previous.templateId != original.id || original.id != updated.id ||
                        previous.templateVersion != original.version || previous.treeHash != original.versionedContentHash ||
                        previous.hashVersion != current.hashVersion)
                        throw new InvalidDataException("缺少匹配的独立模板封存基线。" + sealError);
                    EmberProjectSetup.GuardDerivedVersion(original,updated,assetsPath);
                    if (!TryValidateTemplateAssets(assetsPath, out var hash, out var error) || hash != updated.contentHash)
                        throw new InvalidDataException("模板内容或 GUID 错误。" + error);
                    if (!previous.files.Any(f => f.path == EmberSceneMigration.Manifest))
                    {
                        if (!patchLevel || removed + guidChanges != 0 || added == 0 ||
                            updated.migrations.Any(EmberSceneMigration.IsHandler))
                            throw new InvalidDataException("仅支持首次前向补丁，禁止删除、换 GUID 或重复声明。");
                        var oldPaths = new HashSet<string>(previous.files.Select(f => f.path), StringComparer.Ordinal);
                        paths = current.files.Where(f => !oldPaths.Contains(f.path)).Select(f => f.path).ToArray();
                        candidate = EmberSceneMigration.Bind(assetsPath, previous, current, samples);
                        EmberSceneMigration.RequireDeclaration(candidate, sceneMigrationJson);
                        migrationDeclared = true;
                        blocked = false;
                    }
                    else if (EmberProjectSetup.IsStructureDraft(original))
                    {
                        if (!patchLevel || !string.IsNullOrEmpty(sceneMigrationJson) || guidChanges != 0 ||
                            updated.version != BuildBumpedMetadata(original, 2).version ||
                            updated.contentHash != original.contentHash)
                            throw new InvalidDataException("结构迁移须单独封存为下一补丁。");
                        EmberSceneMigration.CheckRetainedSource(assetsPath, original, updated);
                        EmberProjectSetup.VerifyStructure(original, previous,
                            EmberProjectSetup.StructureComparison(current), assetsPath);
                        var before = previous.files.ToDictionary(f => f.path, f => f.hash);
                        var after = current.files.ToDictionary(f => f.path, f => f.hash);
                        paths = before.Keys.Union(after.Keys).Where(p => !before.ContainsKey(p) ||
                            !after.ContainsKey(p) || before[p] != after[p]).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                        blocked = false;
                        reason = "已还原并核对结构迁移与原封存，保留场景声明。";
                    }
                    else if (removed + guidChanges != 0 || added > 0 && (!patchLevel || string.IsNullOrEmpty(original.parentId)) ||
                        !string.IsNullOrEmpty(sceneMigrationJson) ||
                        updated.migrations.Count(EmberSceneMigration.IsHandler) != 1 ||
                        !File.Exists(Path.Combine(assetsPath, EmberSceneMigration.Manifest)))
                        throw new InvalidDataException("已接入模板仅支持保留声明的普通内容更新。");
                    else
                    {
                        EmberSceneMigration.CheckRetainedSource(assetsPath, original, updated);
                        if (added > 0)
                        {
                            // GuardDerivedVersion 已验证旧封存、场景契约、目录与新增资源配对。
                            var known = new HashSet<string>(previous.files.Select(f => f.path), StringComparer.Ordinal);
                            paths = current.files.Where(f => !known.Contains(f.path)).Select(f => f.path).ToArray();
                            blocked = false;
                            reason = $"保留原场景迁移声明，已有目录内新增 {added} 个文件（含 meta）。";
                        }
                    }
                }
                catch (Exception exception)
                {
                    blocked = true;
                    reason = "EMB-2113 " + exception.Message +
                        (!string.IsNullOrEmpty(original.parentId) || original.migrations.Any(EmberSceneMigration.IsHandler)
                            ? " 请核对封存、父链和已保存的兼容内容，保留旧声明。首次适配或父内容改变请使用 derived_adapt。"
                            : " 请通过项目中心 bump 的 sceneMigrationJson 核对声明。");
                }
            }
            return new TemplateSealCheck(
                updated.id,
                original.version,
                updated.version,
                previous?.templateVersion,
                hasComparison,
                patchLevel,
                added,
                removed,
                guidChanges,
                migrationDeclared,
                blocked,
                reason ?? BuildSealMessage(updated, original, sealError, hasComparison, patchLevel,
                    migrationDeclared, added, removed, guidChanges, samples),
                samples) { Candidate = candidate, MigrationPaths = paths,
                    OrdinaryPatchRestriction = blocked && reason == null && patchLevel && structural > 0 };
        }

        /// <summary>校验全部模板的单继承谱系，报告父缺失、id 冲突和循环。</summary>
        internal static List<TemplateGraphIssue> ValidateTemplateGraph(IEnumerable<TemplateInfo> templates)
        {
            var issues = new List<TemplateGraphIssue>();
            var map = BuildTemplateMap(templates, issues);
            foreach (var pair in map)
            {
                if (string.IsNullOrEmpty(pair.Value.parentId)) continue;
                ValidateLineage(pair.Value, map, issues);
            }
            return issues;
        }

        /// <summary>构建完整父模板同步计划；只读目录与 metadata，不执行任何写入。</summary>
        internal static TemplateSyncPlan BuildParentSyncPlan(
            TemplateInfo child,
            IEnumerable<TemplateInfo> templates,
            string parentAssetsPath,
            string parentSnapshotAssetsPath,
            string childAssetsPath)
        {
            if (child == null)
                throw new ArgumentNullException(nameof(child));

            var templateList = new List<TemplateInfo>();
            if (templates != null)
            {
                foreach (var template in templates)
                    templateList.Add(template);
            }

            if (string.IsNullOrEmpty(child.parentId))
            {
                if (child.schemaVersion != CurrentSchemaVersion
                    || string.IsNullOrEmpty(child.contentHash)
                    || string.IsNullOrEmpty(child.versionedContentHash))
                {
                    return CreatePlan(
                        child,
                        TemplateSyncStatus.MetadataNotInitialized,
                        $"模板 [{child.id}] 尚未完成 schema v{CurrentSchemaVersion} 元数据初始化。",
                        null,
                        null,
                        null,
                        null,
                        false);
                }

                TemplateDirectorySnapshot rootSnapshot;
                try
                {
                    rootSnapshot = CaptureDirectory(childAssetsPath);
                }
                catch (Exception ex)
                {
                    return CreatePlan(
                        child,
                        TemplateSyncStatus.TemplateContentDirty,
                        $"模板 [{child.id}] 内容不可用：{ex.Message}",
                        null,
                        null,
                        null,
                        null,
                        false);
                }

                if (!TryValidateAssetMetadata(rootSnapshot, out var rootError))
                {
                    return CreatePlan(
                        child,
                        TemplateSyncStatus.InvalidAssetMetadata,
                        $"模板 [{child.id}] 资产 metadata 无效：{rootError}",
                        null,
                        null,
                        rootSnapshot.ContentHash,
                        null,
                        false);
                }
                if (!string.Equals(rootSnapshot.ContentHash, child.contentHash, StringComparison.Ordinal))
                {
                    return CreatePlan(
                        child,
                        TemplateSyncStatus.TemplateContentDirty,
                        $"模板 [{child.id}] 的磁盘内容与 contentHash 不一致。",
                        null,
                        null,
                        rootSnapshot.ContentHash,
                        null,
                        false);
                }

                return CreatePlan(
                    child,
                    TemplateSyncStatus.Root,
                    null,
                    null,
                    null,
                    rootSnapshot.ContentHash,
                    null,
                    false);
            }

            var graphIssues = ValidateTemplateGraph(templateList);
            foreach (var issue in graphIssues)
            {
                if (issue.TemplateId != child.id) continue;
                return CreatePlan(
                    child,
                    issue.Status,
                    issue.Message,
                    null,
                    null,
                    null,
                    null,
                    false);
            }

            var parent = FindTemplate(templateList, child.parentId);
            if (parent == null)
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.ParentMissing,
                    $"父模板 [{child.parentId}] 不存在。",
                    null,
                    null,
                    null,
                    null,
                    false);
            }

            if (child.schemaVersion != CurrentSchemaVersion
                || parent.schemaVersion != CurrentSchemaVersion
                || string.IsNullOrEmpty(child.parentVersion)
                || string.IsNullOrEmpty(child.parentContentHash)
                || string.IsNullOrEmpty(child.contentHash)
                || string.IsNullOrEmpty(child.versionedContentHash)
                || string.IsNullOrEmpty(parent.contentHash)
                || string.IsNullOrEmpty(parent.versionedContentHash))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.MetadataNotInitialized,
                    $"模板 [{child.id}] 或父模板 [{parent.id}] 尚未完成 schema v{CurrentSchemaVersion} 元数据初始化。",
                    null,
                    null,
                    null,
                    null,
                    false);
            }

            TemplateDirectorySnapshot oldParent;
            try
            {
                oldParent = CaptureDirectory(parentSnapshotAssetsPath);
            }
            catch (Exception ex)
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.SnapshotMissingOrCorrupted,
                    $"父模板基线快照不可用：{ex.Message}",
                    null,
                    null,
                    null,
                    null,
                    false);
            }

            TemplateDirectorySnapshot currentParent;
            try
            {
                currentParent = CaptureDirectory(parentAssetsPath);
            }
            catch (Exception ex)
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.ParentMissing,
                    $"父模板内容不可用：{ex.Message}",
                    oldParent.ContentHash,
                    null,
                    null,
                    null,
                    false);
            }

            TemplateDirectorySnapshot currentChild;
            try
            {
                currentChild = CaptureDirectory(childAssetsPath);
            }
            catch (Exception ex)
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.TemplateContentDirty,
                    $"派生模板内容不可用：{ex.Message}",
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    null,
                    null,
                    false);
            }

            if (!TryValidateAssetMetadata(oldParent, out var snapshotError))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.SnapshotMissingOrCorrupted,
                    snapshotError,
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    currentChild.ContentHash,
                    null,
                    false);
            }

            if (!TryValidateAssetMetadata(currentParent, out var parentError))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.InvalidAssetMetadata,
                    $"父模板资产 metadata 无效：{parentError}",
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    currentChild.ContentHash,
                    null,
                    false);
            }

            if (!TryValidateAssetMetadata(currentChild, out var childError))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.InvalidAssetMetadata,
                    $"派生模板资产 metadata 无效：{childError}",
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    currentChild.ContentHash,
                    null,
                    false);
            }

            if (!string.Equals(currentParent.ContentHash, parent.contentHash, StringComparison.Ordinal))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.TemplateContentDirty,
                    $"父模板 [{parent.id}] 的磁盘内容与 contentHash 不一致，请先通过模板开发页保存。",
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    currentChild.ContentHash,
                    null,
                    false);
            }

            if (!string.Equals(parent.contentHash, parent.versionedContentHash, StringComparison.Ordinal))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.ParentUnversioned,
                    $"父模板 [{parent.id}] 有未版本化内容，请先 bump 父模板版本。",
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    currentChild.ContentHash,
                    null,
                    false);
            }

            if (!string.Equals(currentChild.ContentHash, child.contentHash, StringComparison.Ordinal))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.TemplateContentDirty,
                    $"派生模板 [{child.id}] 的磁盘内容与 contentHash 不一致，请先保存或恢复模板内容。",
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    currentChild.ContentHash,
                    null,
                    false);
            }

            if (!string.Equals(oldParent.ContentHash, child.parentContentHash, StringComparison.Ordinal))
            {
                return CreatePlan(
                    child,
                    TemplateSyncStatus.SnapshotMissingOrCorrupted,
                    $"模板 [{child.id}] 的 ParentSnapshot~ 与 parentContentHash 不一致。",
                    oldParent.ContentHash,
                    currentParent.ContentHash,
                    currentChild.ContentHash,
                    null,
                    false);
            }

            var changes = IsFrameworkOnlySync(child, parent, oldParent.ContentHash, currentParent.ContentHash)
                ? new List<TemplateChange>()
                : BuildThreeWayChanges(oldParent, currentParent, currentChild);
            bool parentChanged = !string.Equals(child.parentVersion, parent.version, StringComparison.Ordinal)
                || !string.Equals(child.parentContentHash, parent.contentHash, StringComparison.Ordinal)
                || !string.Equals(child.frameworkVersion, parent.frameworkVersion, StringComparison.Ordinal);
            return CreatePlan(
                child,
                parentChanged ? TemplateSyncStatus.ParentChanged : TemplateSyncStatus.Synced,
                null,
                oldParent.ContentHash,
                currentParent.ContentHash,
                currentChild.ContentHash,
                changes,
                parentChanged);
        }

        /// <summary>仅更新框架兼容声明时，子模板独有的场景配置 GUID 不参与合并。</summary>
        internal static bool IsFrameworkOnlySync(TemplateInfo child, TemplateInfo parent,
            string snapshotHash, string parentHash)
            => snapshotHash == parentHash && child.parentVersion == parent.version
                && child.frameworkVersion != parent.frameworkVersion;

        /// <summary>直接构建 O/N/C 目录的文件级三方差异，供纯引擎测试与后续事务复用。</summary>
        internal static List<TemplateChange> BuildThreeWayChanges(
            string oldParentAssetsPath,
            string currentParentAssetsPath,
            string currentChildAssetsPath)
        {
            return BuildThreeWayChanges(
                CaptureDirectory(oldParentAssetsPath),
                CaptureDirectory(currentParentAssetsPath),
                CaptureDirectory(currentChildAssetsPath));
        }

        /// <summary>校验模板 Assets 的资源/.meta 配对与 GUID 唯一性，并返回实时树 hash。</summary>
        internal static bool TryValidateTemplateAssets(
            string assetsPath,
            out string contentHash,
            out string error)
        {
            try
            {
                var snapshot = CaptureDirectory(assetsPath);
                contentHash = snapshot.ContentHash;
                return TryValidateAssetMetadata(snapshot, out error);
            }
            catch (Exception ex)
            {
                contentHash = null;
                error = ex.Message;
                return false;
            }
        }

        /// <summary>判断项目编辑副本记录是否落后于模板存储。</summary>
        internal static bool IsEditingRecordStale(
            EditingTemplateRecord record,
            TemplateInfo template)
        {
            if (record == null || template == null) return true;
            if (!string.Equals(record.templateId, template.id, StringComparison.Ordinal)) return true;
            if (string.IsNullOrEmpty(record.templateVersion)
                || string.IsNullOrEmpty(record.contentHash))
                return true;
            return !string.Equals(record.templateVersion, template.version, StringComparison.Ordinal)
                || !string.Equals(record.contentHash, template.contentHash, StringComparison.Ordinal);
        }

        private static List<TemplateChange> BuildThreeWayChanges(
            TemplateDirectorySnapshot oldParent,
            TemplateDirectorySnapshot currentParent,
            TemplateDirectorySnapshot currentChild)
        {
            var units = BuildChangeUnits(oldParent, currentParent, currentChild);
            var changes = new List<TemplateChange>();
            foreach (var unit in units)
            {
                var kind = ClassifyChange(unit, oldParent, currentParent, currentChild);
                if (!kind.HasValue) continue;

                var fileChanges = new List<TemplateFileChange>();
                unit.Paths.Sort(StringComparer.Ordinal);
                foreach (var path in unit.Paths)
                {
                    oldParent.Files.TryGetValue(path, out var oldFile);
                    currentParent.Files.TryGetValue(path, out var parentFile);
                    currentChild.Files.TryGetValue(path, out var childFile);
                    fileChanges.Add(new TemplateFileChange(
                        path,
                        oldFile?.Hash,
                        parentFile?.Hash,
                        childFile?.Hash,
                        oldFile?.Guid,
                        parentFile?.Guid,
                        childFile?.Guid));
                }

                changes.Add(new TemplateChange(
                    unit.UnitPath,
                    unit.UnitKind,
                    kind.Value,
                    GetRecommendedChoice(kind.Value),
                    fileChanges));
            }

            changes.Sort((left, right) =>
            {
                int pathCompare = StringComparer.Ordinal.Compare(left.UnitPath, right.UnitPath);
                return pathCompare != 0 ? pathCompare : left.UnitKind.CompareTo(right.UnitKind);
            });
            return changes;
        }

        private static List<ChangeUnitBuilder> BuildChangeUnits(
            TemplateDirectorySnapshot oldParent,
            TemplateDirectorySnapshot currentParent,
            TemplateDirectorySnapshot currentChild)
        {
            var allPaths = new HashSet<string>(StringComparer.Ordinal);
            AddFilePaths(allPaths, oldParent);
            AddFilePaths(allPaths, currentParent);
            AddFilePaths(allPaths, currentChild);

            var units = new Dictionary<string, ChangeUnitBuilder>(StringComparer.Ordinal);
            foreach (var path in allPaths)
            {
                GetChangeUnitIdentity(
                    path,
                    oldParent,
                    currentParent,
                    currentChild,
                    out var key,
                    out var unitPath,
                    out var unitKind);

                if (!units.TryGetValue(key, out var unit))
                {
                    unit = new ChangeUnitBuilder(unitPath, unitKind);
                    units.Add(key, unit);
                }
                unit.Paths.Add(path);
            }

            return new List<ChangeUnitBuilder>(units.Values);
        }

        private static void AddFilePaths(
            HashSet<string> target,
            TemplateDirectorySnapshot snapshot)
        {
            foreach (var path in snapshot.Files.Keys)
                target.Add(path);
        }

        private static void GetChangeUnitIdentity(
            string relativePath,
            TemplateDirectorySnapshot oldParent,
            TemplateDirectorySnapshot currentParent,
            TemplateDirectorySnapshot currentChild,
            out string key,
            out string unitPath,
            out TemplateChangeUnitKind unitKind)
        {
            unitPath = relativePath.EndsWith(".meta", StringComparison.Ordinal)
                ? relativePath.Substring(0, relativePath.Length - ".meta".Length)
                : relativePath;

            var pathTypeConflictRoot = FindPathTypeConflictRoot(
                unitPath,
                oldParent,
                currentParent,
                currentChild);
            if (pathTypeConflictRoot != null)
            {
                unitPath = pathTypeConflictRoot;
                unitKind = TemplateChangeUnitKind.PathTypeConflict;
                key = "P:" + unitPath;
                return;
            }

            bool appearsAsFile = oldParent.Files.ContainsKey(unitPath)
                || currentParent.Files.ContainsKey(unitPath)
                || currentChild.Files.ContainsKey(unitPath);
            bool appearsAsDirectory = oldParent.Directories.Contains(unitPath)
                || currentParent.Directories.Contains(unitPath)
                || currentChild.Directories.Contains(unitPath);

            if (appearsAsFile && appearsAsDirectory)
            {
                unitKind = TemplateChangeUnitKind.PathTypeConflict;
                key = "P:" + unitPath;
            }
            else if (appearsAsDirectory)
            {
                unitKind = TemplateChangeUnitKind.DirectoryMetadata;
                key = "D:" + unitPath;
            }
            else
            {
                unitKind = TemplateChangeUnitKind.Asset;
                key = "A:" + unitPath;
            }
        }

        private static string FindPathTypeConflictRoot(
            string path,
            TemplateDirectorySnapshot oldParent,
            TemplateDirectorySnapshot currentParent,
            TemplateDirectorySnapshot currentChild)
        {
            int separatorIndex = -1;
            while (true)
            {
                separatorIndex = path.IndexOf('/', separatorIndex + 1);
                var candidate = separatorIndex < 0
                    ? path
                    : path.Substring(0, separatorIndex);
                bool appearsAsFile = oldParent.Files.ContainsKey(candidate)
                    || currentParent.Files.ContainsKey(candidate)
                    || currentChild.Files.ContainsKey(candidate);
                bool appearsAsDirectory = oldParent.Directories.Contains(candidate)
                    || currentParent.Directories.Contains(candidate)
                    || currentChild.Directories.Contains(candidate);
                if (appearsAsFile && appearsAsDirectory)
                    return candidate;
                if (separatorIndex < 0) return null;
            }
        }

        private static TemplateChangeKind? ClassifyChange(
            ChangeUnitBuilder unit,
            TemplateDirectorySnapshot oldParent,
            TemplateDirectorySnapshot currentParent,
            TemplateDirectorySnapshot currentChild)
        {
            bool oldExists = UnitExists(unit, oldParent);
            bool parentExists = UnitExists(unit, currentParent);
            bool childExists = UnitExists(unit, currentChild);
            bool parentMatchesOld = UnitsEqual(unit, currentParent, oldParent);
            bool childMatchesOld = UnitsEqual(unit, currentChild, oldParent);
            bool parentMatchesChild = UnitsEqual(unit, currentParent, currentChild);

            if (HasCurrentPathTypeConflict(unit, currentParent, currentChild))
                return TemplateChangeKind.ConflictPathTypeChanged;
            if (!parentMatchesChild && HasGuidMismatch(unit, currentParent, currentChild))
            {
                // 内容一致、仅 .meta GUID 不同：0.32 一律自动保留本地（不写盘、不用引用检查）。
                // 内容也确实不同时仍是真实 GUID 冲突，交人工决策。
                return UnitsEqualIgnoringGuid(unit, currentParent, currentChild)
                    ? TemplateChangeKind.IdentityDrift
                    : TemplateChangeKind.ConflictGuidMismatch;
            }

            if (oldExists)
            {
                if (parentExists)
                {
                    if (childExists)
                    {
                        if (parentMatchesOld && childMatchesOld) return null;
                        if (!parentMatchesOld && childMatchesOld)
                            return TemplateChangeKind.AdoptParentModification;
                        if (parentMatchesOld && !childMatchesOld)
                            return TemplateChangeKind.KeepChildModification;
                        if (parentMatchesChild)
                            return TemplateChangeKind.AlreadyMatchesParent;
                        return TemplateChangeKind.ConflictConcurrentModification;
                    }

                    return parentMatchesOld
                        ? TemplateChangeKind.KeepChildDeletion
                        : TemplateChangeKind.ConflictParentModificationChildDeletion;
                }

                if (!childExists) return null;
                if (unit.UnitKind == TemplateChangeUnitKind.DirectoryMetadata
                    && childMatchesOld
                    && ChildHasModifiedDescendant(unit.UnitPath, oldParent, currentChild))
                {
                    return TemplateChangeKind.ConflictParentDeletionChildModification;
                }
                return childMatchesOld
                    ? TemplateChangeKind.AdoptParentDeletion
                    : TemplateChangeKind.ConflictParentDeletionChildModification;
            }

            if (parentExists)
            {
                if (!childExists) return TemplateChangeKind.AdoptParentAddition;
                return parentMatchesChild
                    ? TemplateChangeKind.AlreadyMatchesParent
                    : TemplateChangeKind.ConflictConcurrentAddition;
            }

            return childExists ? TemplateChangeKind.KeepChildAddition : null;
        }

        private static bool ChildHasModifiedDescendant(
            string directoryPath,
            TemplateDirectorySnapshot oldParent,
            TemplateDirectorySnapshot currentChild)
        {
            string prefix = directoryPath + "/";
            foreach (var pair in currentChild.Files)
            {
                if (!pair.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                oldParent.Files.TryGetValue(pair.Key, out var oldFile);
                if (!string.Equals(pair.Value.Hash, oldFile?.Hash, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static TemplateConflictChoice GetRecommendedChoice(TemplateChangeKind kind)
        {
            switch (kind)
            {
                case TemplateChangeKind.AdoptParentAddition:
                case TemplateChangeKind.AdoptParentModification:
                case TemplateChangeKind.AdoptParentDeletion:
                    return TemplateConflictChoice.AcceptParent;

                case TemplateChangeKind.KeepChildAddition:
                case TemplateChangeKind.KeepChildModification:
                case TemplateChangeKind.KeepChildDeletion:
                case TemplateChangeKind.AlreadyMatchesParent:
                case TemplateChangeKind.IdentityDrift:
                case TemplateChangeKind.KeepChildGenerated:
                case TemplateChangeKind.KeepChildSeeded:
                    return TemplateConflictChoice.KeepChild;

                default:
                    return TemplateConflictChoice.Unresolved;
            }
        }

        private static bool UnitExists(
            ChangeUnitBuilder unit,
            TemplateDirectorySnapshot snapshot)
        {
            foreach (var path in unit.Paths)
            {
                if (snapshot.Files.ContainsKey(path)) return true;
            }
            return false;
        }

        private static bool UnitsEqual(
            ChangeUnitBuilder unit,
            TemplateDirectorySnapshot left,
            TemplateDirectorySnapshot right)
        {
            foreach (var path in unit.Paths)
            {
                left.Files.TryGetValue(path, out var leftFile);
                right.Files.TryGetValue(path, out var rightFile);
                if (!string.Equals(leftFile?.Hash, rightFile?.Hash, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 忽略 .meta GUID 后比较两个单元：非 .meta 文件按内容 hash，.meta 按"GUID 归一化 hash"。
        /// 用于把"仅身份漂移"从真实 GUID 冲突里分出来。
        /// </summary>
        private static bool UnitsEqualIgnoringGuid(
            ChangeUnitBuilder unit,
            TemplateDirectorySnapshot left,
            TemplateDirectorySnapshot right)
        {
            foreach (var path in unit.Paths)
            {
                left.Files.TryGetValue(path, out var leftFile);
                right.Files.TryGetValue(path, out var rightFile);
                bool isMeta = path.EndsWith(".meta", StringComparison.Ordinal);
                if (isMeta && !string.IsNullOrEmpty(leftFile?.GuidNormalizedHash)
                    && !string.IsNullOrEmpty(rightFile?.GuidNormalizedHash))
                {
                    if (!string.Equals(leftFile.GuidNormalizedHash, rightFile.GuidNormalizedHash,
                            StringComparison.Ordinal))
                        return false;
                    continue;
                }
                if (!string.Equals(leftFile?.Hash, rightFile?.Hash, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static bool HasGuidMismatch(
            ChangeUnitBuilder unit,
            TemplateDirectorySnapshot currentParent,
            TemplateDirectorySnapshot currentChild)
        {
            foreach (var path in unit.Paths)
            {
                if (!path.EndsWith(".meta", StringComparison.Ordinal)) continue;
                currentParent.Files.TryGetValue(path, out var parentMeta);
                currentChild.Files.TryGetValue(path, out var childMeta);
                if (parentMeta == null || childMeta == null) continue;
                if (string.IsNullOrEmpty(parentMeta.Guid) || string.IsNullOrEmpty(childMeta.Guid))
                    continue;
                if (!string.Equals(parentMeta.Guid, childMeta.Guid, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool HasCurrentPathTypeConflict(
            ChangeUnitBuilder unit,
            TemplateDirectorySnapshot currentParent,
            TemplateDirectorySnapshot currentChild)
        {
            if (unit.UnitKind != TemplateChangeUnitKind.PathTypeConflict) return false;
            var parentType = GetPathType(unit.UnitPath, currentParent);
            var childType = GetPathType(unit.UnitPath, currentChild);
            return parentType != TemplatePathType.Missing
                && childType != TemplatePathType.Missing
                && parentType != childType;
        }

        private static TemplatePathType GetPathType(
            string path,
            TemplateDirectorySnapshot snapshot)
        {
            if (snapshot.Files.ContainsKey(path)) return TemplatePathType.File;
            if (snapshot.Directories.Contains(path)) return TemplatePathType.Directory;
            return TemplatePathType.Missing;
        }

        private static TemplateDirectorySnapshot CaptureDirectory(string assetsPath)
        {
            if (string.IsNullOrWhiteSpace(assetsPath))
                throw new ArgumentException("模板 Assets 路径不能为空。", nameof(assetsPath));
            EmberTemplateTransaction.ValidateDirectorySafety(assetsPath);

            var root = Path.GetFullPath(assetsPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(root))
                throw new DirectoryNotFoundException($"模板 Assets 目录不存在：{root}");

            var files = new Dictionary<string, TemplateFileFingerprint>(StringComparer.Ordinal);
            var directories = new HashSet<string>(StringComparer.Ordinal);
            var allPaths = new List<string>();

            foreach (var directory in Directory.GetDirectories(root, "*", SearchOption.AllDirectories))
            {
                var relativePath = ToRelativePath(root, directory);
                directories.Add(relativePath);
                allPaths.Add(relativePath);
            }

            var paths = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            var entries = EmberTemplateTransaction.ReadOrdered(paths.Length, index =>
            {
                string file = paths[index];
                var relativePath = ToRelativePath(root, file);
                string guid = null;
                bool isFolderMetadata = false;
                byte[] bytes = File.ReadAllBytes(file);
                if (relativePath.EndsWith(".meta", StringComparison.Ordinal))
                    ReadMetaProperties(bytes, out guid, out isFolderMetadata);
                var fingerprint = new TemplateFileFingerprint(
                    relativePath,
                    ComputeTemplateFileContentHash(relativePath, bytes),
                    relativePath.EndsWith(".meta", StringComparison.Ordinal)
                        ? EmberContentHash.ComputeMetaHashIgnoringGuid(
                            relativePath, bytes, EmberContentHash.CurrentVersion)
                        : null,
                    guid,
                    isFolderMetadata);
                return (relativePath, fingerprint);
            });
            foreach (var (relativePath, fingerprint) in entries)
            {
                files.Add(relativePath, fingerprint);
                allPaths.Add(relativePath);
            }

            // Git 不保存空目录。folderAsset .meta 因而可能是空目录在模板仓库中的
            // 唯一物化表示；把它恢复为目录路径，三方计划仍可按目录单元处理。
            foreach (var pair in files)
            {
                if (!pair.Value.IsFolderMetadata) continue;
                var targetPath = pair.Key.Substring(0, pair.Key.Length - ".meta".Length);
                if (files.ContainsKey(targetPath) || directories.Contains(targetPath)) continue;
                directories.Add(targetPath);
                allPaths.Add(targetPath);
            }

            ValidateCaseInsensitivePathUniqueness(allPaths);
            return new TemplateDirectorySnapshot(
                root,
                files,
                directories,
                ComputeTreeHash(files.Values));
        }

        private static string ComputeTreeHash(IEnumerable<TemplateFileFingerprint> fingerprints)
        {
            // 序列化与归一化规则统一由 EmberContentHash 承担；v1 取值必须与历史封存值逐字节一致。
            var files = new List<KeyValuePair<string, string>>();
            foreach (var file in fingerprints)
                files.Add(new KeyValuePair<string, string>(file.RelativePath, file.Hash));
            return EmberContentHash.ComputeTree(files, EmberContentHash.CurrentVersion);
        }

        private static string ToRelativePath(string root, string path)
        {
            return path.Substring(root.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace('\\', '/');
        }

        // 只认 Unity 顶层声明，不能把 importer 的嵌套字段当成目录。
        internal static bool IsFolderMetadataLine(string line)
            => Regex.IsMatch(line, @"^folderAsset:\s*yes\s*$");

        private static void ReadMetaProperties(
            byte[] bytes,
            out string guid,
            out bool isFolderMetadata)
        {
            guid = null;
            isFolderMetadata = false;
            using var reader = new StreamReader(new MemoryStream(bytes), System.Text.Encoding.UTF8, true);
            while (reader.ReadLine() is string line)
            {
                var match = Regex.Match(line, @"^guid:\s*(\S+)\s*$");
                if (match.Success)
                    guid = match.Groups[1].Value;
                if (IsFolderMetadataLine(line))
                    isFolderMetadata = true;
            }
        }

        private static bool TryValidateAssetMetadata(
            TemplateDirectorySnapshot snapshot,
            out string error)
        {
            foreach (var file in snapshot.Files.Keys)
            {
                if (file.EndsWith(".meta", StringComparison.Ordinal)) continue;
                if (snapshot.Files.ContainsKey(file + ".meta")) continue;
                error = $"资源缺少配套 .meta：{file}";
                return false;
            }

            var guidPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in snapshot.Files)
            {
                if (!pair.Key.EndsWith(".meta", StringComparison.Ordinal)) continue;
                var targetPath = pair.Key.Substring(0, pair.Key.Length - ".meta".Length);
                bool targetIsFile = snapshot.Files.ContainsKey(targetPath);
                bool targetIsDirectory = snapshot.Directories.Contains(targetPath);
                if (pair.Value.IsFolderMetadata && targetIsFile)
                {
                    error = $"目录 .meta 对应到资源文件：{pair.Key}";
                    return false;
                }
                if (!pair.Value.IsFolderMetadata && targetIsDirectory)
                {
                    error = $"资源 .meta 对应到目录：{pair.Key}";
                    return false;
                }
                if (!targetIsFile && !targetIsDirectory)
                {
                    error = $"存在孤立 .meta：{pair.Key}";
                    return false;
                }

                if (string.IsNullOrEmpty(pair.Value.Guid))
                {
                    error = $".meta 缺少 GUID：{pair.Key}";
                    return false;
                }

                if (guidPaths.TryGetValue(pair.Value.Guid, out var existing))
                {
                    error = $"模板内 GUID 重复：[{existing}] 与 [{pair.Key}] 共用 {pair.Value.Guid}";
                    return false;
                }
                guidPaths.Add(pair.Value.Guid, pair.Key);
            }

            error = null;
            return true;
        }

        private static Dictionary<string, TemplateInfo> BuildTemplateMap(
            IEnumerable<TemplateInfo> templates,
            List<TemplateGraphIssue> issues)
        {
            var map = new Dictionary<string, TemplateInfo>(StringComparer.Ordinal);
            var caseInsensitiveIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (templates == null) return map;

            foreach (var template in templates)
            {
                if (template == null || string.IsNullOrEmpty(template.id)) continue;
                if (caseInsensitiveIds.TryGetValue(template.id, out var caseCollision)
                    && !string.Equals(caseCollision, template.id, StringComparison.Ordinal))
                {
                    issues.Add(new TemplateGraphIssue(
                        template.id,
                        TemplateSyncStatus.InvalidAssetMetadata,
                        $"模板 id 存在 Windows 大小写碰撞：[{caseCollision}] 与 [{template.id}]。"));
                    continue;
                }
                caseInsensitiveIds[template.id] = template.id;

                if (map.ContainsKey(template.id))
                {
                    issues.Add(new TemplateGraphIssue(
                        template.id,
                        TemplateSyncStatus.InvalidAssetMetadata,
                        $"模板 id 重复：{template.id}"));
                    continue;
                }
                map.Add(template.id, template);
            }
            return map;
        }

        private static void ValidateLineage(
            TemplateInfo source,
            Dictionary<string, TemplateInfo> templates,
            List<TemplateGraphIssue> issues)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var current = source;
            while (current != null && !string.IsNullOrEmpty(current.parentId))
            {
                if (!visited.Add(current.id))
                {
                    issues.Add(new TemplateGraphIssue(
                        source.id,
                        TemplateSyncStatus.CycleDetected,
                        $"模板 [{source.id}] 的父模板谱系存在循环。"));
                    return;
                }

                var parentId = current.parentId;
                if (!templates.TryGetValue(parentId, out current))
                {
                    issues.Add(new TemplateGraphIssue(
                        source.id,
                        TemplateSyncStatus.ParentMissing,
                        $"模板 [{source.id}] 的父模板 [{parentId}] 不存在。"));
                    return;
                }
            }
        }

        private static TemplateInfo FindTemplate(
            IEnumerable<TemplateInfo> templates,
            string templateId)
        {
            if (templates == null) return null;
            foreach (var template in templates)
            {
                if (template != null
                    && string.Equals(template.id, templateId, StringComparison.Ordinal))
                    return template;
            }
            return null;
        }

        private static TemplateSyncPlan CreatePlan(
            TemplateInfo child,
            TemplateSyncStatus status,
            string error,
            string snapshotHash,
            string parentHash,
            string childHash,
            List<TemplateChange> changes,
            bool canApply)
        {
            return new TemplateSyncPlan(
                child.id,
                child.parentId,
                status,
                error,
                snapshotHash,
                parentHash,
                childHash,
                changes,
                canApply);
        }

        /// <summary>检测 Windows 不可表示的大小写路径碰撞，包含目录层级碰撞。</summary>
        internal static void ValidateCaseInsensitivePathUniqueness(IEnumerable<string> relativePaths)
        {
            if (relativePaths == null)
                throw new ArgumentNullException(nameof(relativePaths));

            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in relativePaths)
            {
                if (string.IsNullOrEmpty(path))
                    throw new InvalidDataException("模板包含空相对路径。");

                var normalized = path.Replace('\\', '/');
                var segments = normalized.Split('/');
                var current = new StringBuilder();
                foreach (var segment in segments)
                {
                    if (string.IsNullOrEmpty(segment) || segment == "." || segment == "..")
                        throw new InvalidDataException($"模板包含非法相对路径：{path}");

                    if (current.Length > 0) current.Append('/');
                    current.Append(segment);
                    var candidate = current.ToString();

                    if (seen.TryGetValue(candidate, out var existing)
                        && !string.Equals(existing, candidate, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException(
                            $"模板包含 Windows 大小写路径碰撞：[{existing}] 与 [{candidate}]。");
                    }

                    if (!seen.ContainsKey(candidate))
                        seen.Add(candidate, candidate);
                }
            }
        }

        internal static TemplateInfo Clone(TemplateInfo source)
        {
            if (source == null) return null;
            return new TemplateInfo
            {
                schemaVersion = source.schemaVersion,
                id = source.id,
                displayName = source.displayName,
                description = source.description,
                version = source.version,
                frameworkVersion = source.frameworkVersion,
                channel = source.channel,
                order = source.order,
                parentId = source.parentId,
                parentVersion = source.parentVersion,
                parentContentHash = source.parentContentHash,
                contentHash = source.contentHash,
                versionedContentHash = source.versionedContentHash,
                structureDraftHash = source.structureDraftHash,
                structureDefaultsSource = source.structureDefaultsSource,
                // 保存/封存/父级同步都会经过 Clone；漏拷声明会让 template.json 静默丢失迁移与所有权声明。
                migrations = CloneMigrations(source.migrations),
                generatedFiles = source.generatedFiles == null
                    ? new List<string>() : new List<string>(source.generatedFiles),
                seededFiles = source.seededFiles == null
                    ? new List<string>() : new List<string>(source.seededFiles)
            };
        }

        private static List<TemplateMigrationDeclaration> CloneMigrations(
            List<TemplateMigrationDeclaration> source)
        {
            var result = new List<TemplateMigrationDeclaration>();
            if (source == null) return result;
            foreach (var declaration in source)
            {
                if (declaration == null) continue;
                result.Add(new TemplateMigrationDeclaration
                {
                    id = declaration.id,
                    version = declaration.version,
                    introducedIn = declaration.introducedIn,
                    templateId = declaration.templateId, fromVersion = declaration.fromVersion,
                    fromSealHash = declaration.fromSealHash, targetContentHash = declaration.targetContentHash,
                    structureSha256 = declaration.structureSha256, manifestSha256 = declaration.manifestSha256,
                    factorySha256 = declaration.factorySha256
                });
            }
            return result;
        }

        private static void EnsureSchemaV2(TemplateInfo source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (source.schemaVersion != CurrentSchemaVersion)
            {
                throw new InvalidOperationException(
                    $"模板 [{source.id}] 尚未初始化 schema v{CurrentSchemaVersion} 继承元数据。");
            }
        }

        private static void AddSealSample(List<string> samples, string text)
        {
            if (samples.Count < MaxSealSamples) samples.Add(text);
        }

        private static string BuildSealMessage(
            TemplateInfo updated,
            TemplateInfo original,
            string sealError,
            bool hasComparison,
            bool patchLevel,
            bool migrationDeclared,
            int added,
            int removed,
            int guidChanges,
            List<string> samples)
        {
            void AppendStructural(StringBuilder text)
            {
                text.Append("新增 ").Append(added)
                    .Append(" / 删除 ").Append(removed)
                    .Append(" / GUID 变化 ").Append(guidChanges);
                if (samples.Count > 0) text.Append("；首个变化：").Append(samples[0]);
            }

            string prefix = $"封存 [{updated.id}] {original.version} → {updated.version}：";
            int structural = added + removed + guidChanges;
            if (hasComparison && patchLevel && structural > 0 && !migrationDeclared)
            {
                var blocked = new StringBuilder(prefix);
                blocked.Append("补丁位出现未声明的结构变化（");
                AppendStructural(blocked);
                blocked.Append("）。已写入 0 个文件；请改为次版本（minor）或主版本，")
                    .Append("或在 template.json 的 migrations 声明覆盖本版本的迁移。");
                return EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.SealStructureChanged,
                    blocked.ToString());
            }
            if (!hasComparison)
            {
                return string.IsNullOrEmpty(sealError)
                    ? prefix + "首次封存，已生成结构清单，不做对比。"
                    : prefix + $"上一份 seal-manifest 不可用（{sealError}），本次只重建结构清单、不做对比。";
            }
            if (structural == 0)
                return prefix + "结构未变化，已更新结构清单。";
            var allowed = new StringBuilder(prefix);
            allowed.Append("结构变化（");
            AppendStructural(allowed);
            allowed.Append(migrationDeclared ? "）已由声明的迁移覆盖，放行并更新结构清单。"
                : "），本次不是补丁位封存，允许结构变化，已更新结构清单。");
            return allowed.ToString();
        }

        private static bool IsPatchLevelVersion(string from, string to)
        {
            var oldVersion = ParseVersion(from);
            var newVersion = ParseVersion(to);
            return oldVersion[0] == newVersion[0]
                && oldVersion[1] == newVersion[1]
                && newVersion[2] > oldVersion[2];
        }

        private static bool IsStrictVersion(string version)
        {
            var parts = (version ?? string.Empty).Split('.');
            if (parts.Length != 3) return false;
            foreach (var part in parts)
                if (!int.TryParse(part.Trim(), out _)) return false;
            return true;
        }

        private static int CompareVersion(string left, string right)
        {
            var a = ParseVersion(left);
            var b = ParseVersion(right);
            for (int i = 0; i < a.Length; i++)
            {
                int compare = a[i].CompareTo(b[i]);
                if (compare != 0) return compare;
            }
            return 0;
        }

        /// <summary>模板是否声明了覆盖 (from, to] 的结构迁移；id/version/introducedIn 必须可解析。</summary>
        private static bool HasMigrationCovering(TemplateInfo updated, string from, string to)
        {
            if (updated?.migrations == null) return false;
            foreach (var migration in updated.migrations)
            {
                if (migration == null || string.IsNullOrWhiteSpace(migration.id) || migration.version <= 0)
                    continue;
                if (!IsStrictVersion(migration.introducedIn)) continue;
                if (CompareVersion(migration.introducedIn, from) > 0
                    && CompareVersion(migration.introducedIn, to) <= 0)
                    return true;
            }
            return false;
        }

        private static int[] ParseVersion(string version)
        {
            var parts = (version ?? string.Empty).Split('.');
            var result = new[] { 0, 0, 0 };
            for (int i = 0; i < result.Length && i < parts.Length; i++)
                int.TryParse(parts[i].Trim(), out result[i]);
            return result;
        }

        private sealed class TemplateFileFingerprint
        {
            #region 内部参数

            internal string RelativePath { get; }
            internal string Hash { get; }

            /// <summary>.meta 把 GUID 换成固定占位值后的 hash；非 .meta 或缺少 guid 行时为 null。</summary>
            internal string GuidNormalizedHash { get; }
            internal string Guid { get; }
            internal bool IsFolderMetadata { get; }

            #endregion

            // --------------------------------------------------------

            #region 外部方法

            internal TemplateFileFingerprint(
                string relativePath,
                string hash,
                string guidNormalizedHash,
                string guid,
                bool isFolderMetadata)
            {
                RelativePath = relativePath;
                Hash = hash;
                GuidNormalizedHash = guidNormalizedHash;
                Guid = guid;
                IsFolderMetadata = isFolderMetadata;
            }

            #endregion
        }

        private sealed class TemplateDirectorySnapshot
        {
            #region 内部参数

            internal string RootPath { get; }
            internal Dictionary<string, TemplateFileFingerprint> Files { get; }
            internal HashSet<string> Directories { get; }
            internal string ContentHash { get; }

            #endregion

            // --------------------------------------------------------

            #region 外部方法

            internal TemplateDirectorySnapshot(
                string rootPath,
                Dictionary<string, TemplateFileFingerprint> files,
                HashSet<string> directories,
                string contentHash)
            {
                RootPath = rootPath;
                Files = files;
                Directories = directories;
                ContentHash = contentHash;
            }

            #endregion
        }

        private sealed class ChangeUnitBuilder
        {
            #region 内部参数

            internal string UnitPath { get; }
            internal TemplateChangeUnitKind UnitKind { get; }
            internal List<string> Paths { get; } = new();

            #endregion

            // --------------------------------------------------------

            #region 外部方法

            internal ChangeUnitBuilder(string unitPath, TemplateChangeUnitKind unitKind)
            {
                UnitPath = unitPath;
                UnitKind = unitKind;
            }

            #endregion
        }

        private enum TemplatePathType
        {
            Missing,
            File,
            Directory
        }

        #endregion
    }
}
