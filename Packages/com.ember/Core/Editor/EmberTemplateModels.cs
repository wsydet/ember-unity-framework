// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;

namespace Ember.Core.Editor
{
    /// <summary>模板元数据（Templates~/《模板名》/template.json）。</summary>
    [Serializable]
    public class TemplateInfo
    {
        #region 编辑器面板参数

        public int schemaVersion;
        public string id;
        public string displayName;
        public string description;
        public string version;
        public string frameworkVersion;
        public string channel;
        public int order;
        public string parentId;
        public string parentVersion;
        public string parentContentHash;
        public string contentHash;
        public string versionedContentHash;
        public string structureDraftHash;
        public string structureDefaultsSource;

        /// <summary>声明的结构迁移（数据部分）；0.32 只读取与校验，执行体注册表随 0.33 启用。</summary>
        public List<TemplateMigrationDeclaration> migrations = new();

        /// <summary>项目可再生成的文件（glob）；缺省按 EmberGenerated 约定兜底。</summary>
        public List<string> generatedFiles = new();

        /// <summary>模板只提供初始值、之后归项目的文件（glob）；缺省按内置约定兜底。</summary>
        public List<string> seededFiles = new();

        #endregion
    }

    /// <summary>模板声明的单条结构迁移；只描述"哪个版本引入了哪种迁移"，不含执行体。</summary>
    [Serializable]
    public sealed class TemplateMigrationDeclaration
    {
        #region 编辑器面板参数

        /// <summary>迁移 id（如 ember.font-layout-flat）；执行体在 0.33 的注册表中按 id@version 解析。</summary>
        public string id;

        /// <summary>迁移执行体版本；必须为正数才能被识别。</summary>
        public int version;

        /// <summary>该迁移首次生效的模板版本（x.y.z），必须落在本次封存的版本区间内。</summary>
        public string introducedIn;
        public string templateId, fromVersion, fromSealHash, targetContentHash;
        public string structureSha256, manifestSha256, factorySha256;

        #endregion
    }

    /// <summary>schema v1 → v2 的只读迁移计划；构建计划不会写入模板或元数据。</summary>
    public sealed class TemplateMetadataMigrationPlan
    {
        #region 内部参数

        public TemplateInfo Source { get; }
        public TemplateInfo Migrated { get; }
        public string ComputedContentHash { get; }
        public bool IsRequired { get; }
        public bool CanApply { get; }
        public string Error { get; }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal TemplateMetadataMigrationPlan(
            TemplateInfo source,
            TemplateInfo migrated,
            string computedContentHash,
            bool isRequired,
            bool canApply,
            string error)
        {
            Source = source;
            Migrated = migrated;
            ComputedContentHash = computedContentHash;
            IsRequired = isRequired;
            CanApply = canApply;
            Error = error;
        }

        #endregion
    }

    /// <summary>消费端已部署模板记录（Assets/Editor/EmberDeployedTemplates.json）。</summary>
    [Serializable]
    public class DeployedTemplateRecord
    {
        public int sceneSchema;
        public string sceneProject;
        public bool sceneUpgrade;
        public string sceneLegacyId;
        public EmberLegacyGameplay[] sceneLegacyGameplay;
        public EmberSettingsPresentation sceneLegacySettings;
        #region 编辑器面板参数

        public string templateId;
        public string version;
        public string frameworkVersion;
        public string deployedAt;
        public string contentHash;

        #endregion
    }

    /// <summary>部署记录文件反序列化结构。</summary>
    [Serializable]
    internal class DeployedTemplatesData
    {
        #region 编辑器面板参数

        public string activeTemplateId;
        public List<DeployedTemplateRecord> records = new();

        #endregion
    }

    /// <summary>dev 仓库「当前正在编辑的模板」记录（Assets/Editor/EmberEditingTemplate.json）。</summary>
    [Serializable]
    public class EditingTemplateRecord
    {
        #region 编辑器面板参数

        public string templateId;
        public string templateVersion;
        public string contentHash;
        public string loadedAt;
        public string editingGeneration;
        public string editingMetaHash;
        public string pipelineBefore, fontFolderBefore;

        #endregion
    }

    /// <summary>模板升级等级（已部署版本 → 包内版本）：major=弃用重写 / minor=结构变化 / patch=修复。</summary>
    public enum TemplateUpgradeLevel
    {
        None,
        Patch,
        Minor,
        Major
    }

    /// <summary>模板继承与编辑副本的同步状态。</summary>
    public enum TemplateSyncStatus
    {
        Root,
        Synced,
        ParentChanged,
        ParentUnversioned,
        TemplateContentDirty,
        EditingCopyStale,
        ParentMissing,
        CycleDetected,
        SnapshotMissingOrCorrupted,
        MetadataNotInitialized,
        InvalidAssetMetadata
    }

    /// <summary>父模板、旧基线与派生模板之间的文件单元分类。</summary>
    public enum TemplateChangeKind
    {
        AdoptParentAddition,
        AdoptParentModification,
        AdoptParentDeletion,
        KeepChildAddition,
        KeepChildModification,
        KeepChildDeletion,
        AlreadyMatchesParent,
        ConflictConcurrentAddition,
        ConflictConcurrentModification,
        ConflictParentDeletionChildModification,
        ConflictParentModificationChildDeletion,
        ConflictGuidMismatch,
        ConflictPathTypeChanged,
        AutoMergeScene,

        /// <summary>内容一致、仅 .meta GUID 不同。0.32 一律自动保留本地，不写业务文件。</summary>
        IdentityDrift,

        /// <summary>generatedFiles 声明或 EmberGenerated 约定范围：项目生成物权威，自动保留本地。</summary>
        KeepChildGenerated,

        /// <summary>seededFiles 声明或内置约定范围：自动保留本地、不提示、不阻断。</summary>
        KeepChildSeeded,
        KeepLegacyScene
    }

    /// <summary>文件所有权三分类；None 表示普通模板文件。</summary>
    public enum TemplateFileOwnership
    {
        None,
        Generated,
        Seeded
    }

    /// <summary>冲突文件单元的人工选择。</summary>
    public enum TemplateConflictChoice
    {
        Unresolved,
        KeepChild,
        AcceptParent
    }

    /// <summary>三方变更单元类型；资源文件与同名 .meta 始终属于同一 Asset 单元。</summary>
    public enum TemplateChangeUnitKind
    {
        Asset,
        DirectoryMetadata,
        PathTypeConflict,
        SceneSemantic
    }

    /// <summary>同步计划在事务 stage 中应采用的内容来源；人工冲突未决时为空。</summary>
    public enum TemplateChangeApplyMode
    {
        KeepChild,
        AcceptParent,
        SemanticMerge
    }

    /// <summary>场景语义 dry-run 的结果状态。</summary>
    public enum SceneSemanticMergeStatus
    {
        Succeeded,
        Fallback
    }

    /// <summary>一次显式场景语义 dry-run 的可复核指纹与安全回退原因。</summary>
    public sealed class SceneSemanticMergePreview
    {
        #region 内部参数

        public string ScenePath { get; }
        public string OldHash { get; }
        public string ParentHash { get; }
        public string ChildHash { get; }
        public string MergedHash { get; }
        public string ToolVersion { get; }
        public string RulesHash { get; }
        public string ReportDigest { get; }
        public string ReportSummary { get; }
        public SceneSemanticMergeStatus Status { get; }
        public string FailureReason { get; }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal SceneSemanticMergePreview(
            string scenePath,
            string oldHash,
            string parentHash,
            string childHash,
            string mergedHash,
            string toolVersion,
            string rulesHash,
            string reportDigest,
            string reportSummary,
            SceneSemanticMergeStatus status,
            string failureReason)
        {
            ScenePath = scenePath;
            OldHash = oldHash;
            ParentHash = parentHash;
            ChildHash = childHash;
            MergedHash = mergedHash;
            ToolVersion = toolVersion;
            RulesHash = rulesHash;
            ReportDigest = reportDigest;
            ReportSummary = reportSummary;
            Status = status;
            FailureReason = failureReason;
        }

        #endregion
    }

    /// <summary>单个物理文件在 O/N/C 三方中的 hash 与 GUID 状态。</summary>
    public sealed class TemplateFileChange
    {
        #region 内部参数

        public string RelativePath { get; }
        public string OldHash { get; }
        public string ParentHash { get; }
        public string ChildHash { get; }
        public string OldGuid { get; }
        public string ParentGuid { get; }
        public string ChildGuid { get; }
        public bool OldExists => OldHash != null;
        public bool ParentExists => ParentHash != null;
        public bool ChildExists => ChildHash != null;

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal TemplateFileChange(
            string relativePath,
            string oldHash,
            string parentHash,
            string childHash,
            string oldGuid,
            string parentGuid,
            string childGuid)
        {
            RelativePath = relativePath;
            OldHash = oldHash;
            ParentHash = parentHash;
            ChildHash = childHash;
            OldGuid = oldGuid;
            ParentGuid = parentGuid;
            ChildGuid = childGuid;
        }

        #endregion
    }

    /// <summary>一个原子同步单元的三方分类结果。</summary>
    public sealed class TemplateChange
    {
        #region 内部参数

        public string UnitPath { get; }
        public TemplateChangeUnitKind UnitKind { get; }
        public TemplateChangeKind Kind { get; }
        public TemplateConflictChoice RecommendedChoice { get; }
        public IReadOnlyList<TemplateFileChange> Files { get; }
        public TemplateChangeApplyMode? ApplyMode { get; }
        public SceneSemanticMergePreview SceneMergePreview { get; }
        public bool WillChangeChildContent { get; }
        public bool IsConflict => RecommendedChoice == TemplateConflictChoice.Unresolved;

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal TemplateChange(
            string unitPath,
            TemplateChangeUnitKind unitKind,
            TemplateChangeKind kind,
            TemplateConflictChoice recommendedChoice,
            List<TemplateFileChange> files)
            : this(
                unitPath,
                unitKind,
                kind,
                recommendedChoice,
                files,
                GetDefaultApplyMode(recommendedChoice),
                null,
                recommendedChoice == TemplateConflictChoice.AcceptParent)
        {
        }

        internal TemplateChange(
            string unitPath,
            TemplateChangeUnitKind unitKind,
            TemplateChangeKind kind,
            TemplateConflictChoice recommendedChoice,
            List<TemplateFileChange> files,
            TemplateChangeApplyMode? applyMode,
            SceneSemanticMergePreview sceneMergePreview,
            bool willChangeChildContent)
        {
            UnitPath = unitPath;
            UnitKind = unitKind;
            Kind = kind;
            RecommendedChoice = recommendedChoice;
            Files = files.AsReadOnly();
            ApplyMode = applyMode;
            SceneMergePreview = sceneMergePreview;
            WillChangeChildContent = willChangeChildContent;
        }

        private static TemplateChangeApplyMode? GetDefaultApplyMode(
            TemplateConflictChoice recommendedChoice)
        {
            switch (recommendedChoice)
            {
                case TemplateConflictChoice.KeepChild:
                    return TemplateChangeApplyMode.KeepChild;
                case TemplateConflictChoice.AcceptParent:
                    return TemplateChangeApplyMode.AcceptParent;
                default:
                    return null;
            }
        }

        #endregion
    }

    /// <summary>父模板 → 派生模板的只读三方同步计划。</summary>
    public sealed class TemplateSyncPlan
    {
        #region 内部参数

        public string TemplateId { get; }
        public string ParentId { get; }
        public TemplateSyncStatus Status { get; }
        public string Error { get; }
        public string SnapshotContentHash { get; }
        public string ParentContentHash { get; }
        public string ChildContentHash { get; }
        public IReadOnlyList<TemplateChange> Changes { get; }
        public bool IsEligible { get; }
        public bool HasConflicts { get; }
        public bool HasUnresolvedConflicts => HasConflicts;
        public bool CanApply => IsEligible && !HasUnresolvedConflicts;
        public bool HasSemanticMerges { get; }
        public bool WillChangeChildContent { get; }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal TemplateSyncPlan(
            string templateId,
            string parentId,
            TemplateSyncStatus status,
            string error,
            string snapshotContentHash,
            string parentContentHash,
            string childContentHash,
            List<TemplateChange> changes,
            bool canApply)
        {
            TemplateId = templateId;
            ParentId = parentId;
            Status = status;
            Error = error;
            SnapshotContentHash = snapshotContentHash;
            ParentContentHash = parentContentHash;
            ChildContentHash = childContentHash;
            Changes = (changes ?? new List<TemplateChange>()).AsReadOnly();
            IsEligible = canApply;

            foreach (var change in Changes)
            {
                if (change.IsConflict)
                    HasConflicts = true;
                if (change.ApplyMode == TemplateChangeApplyMode.SemanticMerge)
                    HasSemanticMerges = true;
                if (change.WillChangeChildContent)
                    WillChangeChildContent = true;
            }
        }

        #endregion
    }

    /// <summary>模板谱系校验问题。</summary>
    public sealed class TemplateGraphIssue
    {
        #region 内部参数

        public string TemplateId { get; }
        public TemplateSyncStatus Status { get; }
        public string Message { get; }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal TemplateGraphIssue(string templateId, TemplateSyncStatus status, string message)
        {
            TemplateId = templateId;
            Status = status;
            Message = message;
        }

        #endregion
    }

    /// <summary>封存前结构变化检查结果（只读）。Blocked 为真时封存被拒绝，且不写入任何文件。</summary>
    public sealed class TemplateSealCheck
    {
        #region 内部参数

        public string TemplateId { get; }
        public string FromVersion { get; }
        public string ToVersion { get; }

        /// <summary>上一份 seal-manifest 记录的版本；首次封存或清单不可用时为空。</summary>
        public string PreviousSealVersion { get; }

        /// <summary>是否与上一份封存清单做了对比；首次封存为 false（只生成、不对比）。</summary>
        public bool HasComparison { get; }

        /// <summary>本次封存是否只递增补丁位（同 major.minor、build 增大）。</summary>
        public bool PatchLevel { get; }

        public int AddedPaths { get; }
        public int RemovedPaths { get; }
        public int GuidChanges { get; }

        /// <summary>路径集合或 GUID 变化的总数；内容变化不计入。</summary>
        public int StructuralChanges => AddedPaths + RemovedPaths + GuidChanges;

        /// <summary>template.json 中存在覆盖本次版本的迁移声明。</summary>
        public bool MigrationDeclared { get; }
        public TemplateMigrationDeclaration Candidate { get; internal set; }
        // 只有普通结构变化的补丁限制可通过选择次版、主版解除。
        internal bool OrdinaryPatchRestriction { get; set; }
        internal string[] MigrationPaths { get; set; } = Array.Empty<string>();

        /// <summary>结构变化且无迁移声明时阻断封存（EMB-2113）。</summary>
        public bool Blocked { get; }

        public string Message { get; }

        /// <summary>前若干个结构变化样本（新增/删除/GUID 变化），便于定位。</summary>
        public IReadOnlyList<string> Samples { get; }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal TemplateSealCheck(
            string templateId,
            string fromVersion,
            string toVersion,
            string previousSealVersion,
            bool hasComparison,
            bool patchLevel,
            int addedPaths,
            int removedPaths,
            int guidChanges,
            bool migrationDeclared,
            bool blocked,
            string message,
            List<string> samples)
        {
            TemplateId = templateId;
            FromVersion = fromVersion;
            ToVersion = toVersion;
            PreviousSealVersion = previousSealVersion;
            HasComparison = hasComparison;
            PatchLevel = patchLevel;
            AddedPaths = addedPaths;
            RemovedPaths = removedPaths;
            GuidChanges = guidChanges;
            MigrationDeclared = migrationDeclared;
            Blocked = blocked;
            Message = message;
            Samples = (samples ?? new List<string>()).AsReadOnly();
        }

        #endregion
    }

    /// <summary>
    /// 文件所有权判定：优先使用 template.json 声明，缺失时按约定兜底
    /// （EmberGenerated 路径 → 生成物；三个内置配置 → 种子文件）。只做判定，不写盘。
    /// </summary>
    public static class EmberTemplateOwnership
    {
        #region 内部参数

        private const string GeneratedSegment = "EmberGenerated";

        /// <summary>约定兜底的种子文件：模板只提供初始值，升级一律保留本地。</summary>
        private static readonly string[] ConventionalSeededNames =
        {
            "EmberSceneMapping.asset", "EmberDebugConfig.asset", "EmberPerformanceConfig.asset"
        };

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private static string Normalize(string relativePath)
        {
            string path = (relativePath ?? string.Empty).Replace('\\', '/').Trim();
            while (path.StartsWith("./", StringComparison.Ordinal)) path = path.Substring(2);
            if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                path = path.Substring(0, path.Length - ".meta".Length);
            return path;
        }

        private static string FileName(string path)
        {
            int index = path.LastIndexOf('/');
            return index < 0 ? path : path.Substring(index + 1);
        }

        private static bool MatchesPattern(string pattern, string path)
        {
            if (pattern.IndexOf('*') < 0 && pattern.IndexOf('?') < 0)
                return string.Equals(pattern.TrimEnd('/'), path, StringComparison.OrdinalIgnoreCase);

            var regex = new System.Text.StringBuilder("^");
            for (int i = 0; i < pattern.Length; i++)
            {
                char current = pattern[i];
                if (current == '*')
                {
                    // "**/" 允许零层目录，"**" 跨目录，"*" 不跨目录。
                    if (i + 2 < pattern.Length && pattern[i + 1] == '*' && pattern[i + 2] == '/')
                    {
                        regex.Append("(?:.*/)?");
                        i += 2;
                    }
                    else if (i + 1 < pattern.Length && pattern[i + 1] == '*')
                    {
                        regex.Append(".*");
                        i++;
                    }
                    else
                    {
                        regex.Append("[^/]*");
                    }
                }
                else if (current == '?')
                {
                    regex.Append("[^/]");
                }
                else
                {
                    regex.Append(System.Text.RegularExpressions.Regex.Escape(current.ToString()));
                }
            }
            regex.Append('$');
            return System.Text.RegularExpressions.Regex.IsMatch(
                path, regex.ToString(),
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
                | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }

        private static bool MatchesAny(IReadOnlyList<string> patterns, string path)
        {
            if (patterns == null) return false;
            foreach (string declared in patterns)
            {
                if (string.IsNullOrWhiteSpace(declared)) continue;
                if (MatchesPattern(declared.Replace('\\', '/').Trim(), path)) return true;
            }
            return false;
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>判定一个（相对受管根的）资产路径的所有权；.meta 与其资产同类。</summary>
        public static TemplateFileOwnership Classify(TemplateInfo template, string relativePath)
        {
            string path = Normalize(relativePath);
            if (path.Length == 0) return TemplateFileOwnership.None;

            if (template != null && MatchesAny(template.generatedFiles, path))
                return TemplateFileOwnership.Generated;
            if (template != null && MatchesAny(template.seededFiles, path))
                return TemplateFileOwnership.Seeded;

            // 约定兜底：已发布模板不回头改 template.json 也能获得同等能力。
            if (path.IndexOf('/' + GeneratedSegment + '/', StringComparison.OrdinalIgnoreCase) >= 0
                || path.Equals(GeneratedSegment, StringComparison.OrdinalIgnoreCase))
                return TemplateFileOwnership.Generated;

            string name = FileName(path);
            foreach (string candidate in ConventionalSeededNames)
                if (string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase))
                    return TemplateFileOwnership.Seeded;
            return TemplateFileOwnership.None;
        }

        /// <summary>变更单元的稳定理由码，供回执、日志与 UI 追加说明。</summary>
        public static string ReasonCode(TemplateChangeKind kind)
        {
            switch (kind)
            {
                case TemplateChangeKind.IdentityDrift: return "IdentityDrift";
                case TemplateChangeKind.KeepChildGenerated: return "GeneratedKept";
                case TemplateChangeKind.KeepChildSeeded: return "SeededKept";
                case TemplateChangeKind.KeepLegacyScene: return "LegacySceneLocked";
                case TemplateChangeKind.KeepChildModification: return "LocalOnly";
                case TemplateChangeKind.AdoptParentModification:
                case TemplateChangeKind.AdoptParentAddition: return "TemplateOnly";
                case TemplateChangeKind.ConflictConcurrentModification:
                case TemplateChangeKind.ConflictConcurrentAddition: return "BothModified";
                case TemplateChangeKind.ConflictParentDeletionChildModification: return "DeleteVsEdit";
                case TemplateChangeKind.ConflictParentModificationChildDeletion: return "EditVsDelete";
                case TemplateChangeKind.ConflictPathTypeChanged: return "PathType";
                case TemplateChangeKind.ConflictGuidMismatch: return "GuidMismatch";
                default: return kind.ToString();
            }
        }

        /// <summary>所有权的中文说明，用于面板与回执。</summary>
        public static string Describe(TemplateFileOwnership ownership)
        {
            switch (ownership)
            {
                case TemplateFileOwnership.Generated: return "项目生成物";
                case TemplateFileOwnership.Seeded: return "模板种子";
                default: return "模板文件";
            }
        }

        #endregion
    }
}
