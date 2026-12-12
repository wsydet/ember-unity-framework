// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.Text;

namespace Ember.Core.Editor
{
    /// <summary>模板与部署基线校验的稳定诊断码；可被日志、Skill 与自动化脚本匹配。</summary>
    public static class EmberTemplateDiagnosticCodes
    {
        public const string TemplateContentMismatch = "EMB-2101";
        public const string DeploymentBaselineMissing = "EMB-2102";
        public const string DeploymentBaselineMismatch = "EMB-2103";
        public const string DeploymentBaselineUnrepairable = "EMB-2104";
        public const string HashVersionUnsupported = "EMB-2105";
        public const string MigrationNotRegistered = "EMB-2106";
        public const string PreviewStale = "EMB-2107";
        public const string GuidCollision = "EMB-2108";
        public const string MigrationPostcondition = "EMB-2109";
        public const string UserMergeOverlap = "EMB-2110";
        public const string MoveTargetOccupied = "EMB-2111";
        public const string SchemaVersionMismatch = "EMB-2112";
        public const string SealStructureChanged = "EMB-2113";
    }

    /// <summary>单文件差异分类值。</summary>
    public static class EmberTemplateDiffKinds
    {
        /// <summary>内容规范化后可证明等价，差异仅来自行尾。</summary>
        public const string LineEndingOnly = "LineEndingOnly";

        /// <summary>无逐文件清单时只能列为"可能的行尾差异"，未经证明。</summary>
        public const string Candidate = "Candidate";

        /// <summary>无逐文件清单时只能说明文件存在于一侧，无法区分缺失与多余。</summary>
        public const string MissingOrExtra = "MissingOrExtra";

        /// <summary>内容确实不同（有清单时才能确定）。</summary>
        public const string Content = "Content";

        /// <summary>内容除 .meta 的 GUID 行外完全一致；只报告，不自动改写 GUID。</summary>
        public const string IdentityOnly = "IdentityOnly";

        /// <summary>清单记录的文件在基线副本中缺失。</summary>
        public const string Missing = "Missing";

        /// <summary>基线副本中存在清单未记录的文件。</summary>
        public const string Extra = "Extra";
    }

    /// <summary>可自动修复的类型。</summary>
    public static class EmberTemplateRepairKinds
    {
        public const string LineEnding = "LineEnding";

        /// <summary>按基线副本与部署记录重建过期的 baseline.json（不修改 Assets）。</summary>
        public const string Manifest = "Manifest";
        public const string None = "None";
    }

    /// <summary>校验对象类型：模板原稿、部署基线或无法判定。</summary>
    internal enum EmberTemplateArtifactKind
    {
        Auto,
        Template,
        DeploymentBaseline
    }

    /// <summary>一个文件的差异描述；没有逐文件清单时 expectedHash 为空。</summary>
    [Serializable]
    public sealed class TemplateTreeDiff
    {
        public string path;
        public string kind;
        public string expectedHash;
        public string actualHash;
        public string expectedGuid;
        public string actualGuid;
        public long size;
    }

    /// <summary>只读诊断结果；不包含任何写入授权。</summary>
    [Serializable]
    public sealed class TemplateBaselineDiagnosis
    {
        public string templateId;
        public string templateVersion;
        public string artifact;
        public string diagnosisCode;
        public string message;
        public string expectedHash;
        public string actualHash;
        public int hashVersion;
        public bool ok;
        public bool repairable;
        public string repairKind = EmberTemplateRepairKinds.None;

        /// <summary>baseline.json 状态（见 EmberTemplateBaselineStates；legacy 时为 Missing）。</summary>
        public string manifestStatus;

        public List<TemplateTreeDiff> diffs = new();

        public IReadOnlyList<TemplateTreeDiff> Diffs => diffs;

        /// <summary>首个差异；没有可定位差异时为空。</summary>
        public TemplateTreeDiff FirstDiff => diffs.Count > 0 ? diffs[0] : null;

        /// <summary>没有 baseline.json 逐文件清单（legacy 基线）。</summary>
        public bool ManifestMissing => manifestStatus == EmberTemplateBaselineStates.Missing;

        /// <summary>baseline.json 与部署记录不一致，被视为可重建的过期缓存。</summary>
        public bool ManifestStale => manifestStatus == EmberTemplateBaselineStates.Stale;
    }

    /// <summary>基线修复回执中的单个文件记录。</summary>
    [Serializable]
    public sealed class TemplateBaselineRepairFile
    {
        public string path;
        public string oldHash;
        public string newHash;
        public long size;
    }

    /// <summary>基线行尾修复的回执；与备份目录一同落盘，可独立复核。</summary>
    [Serializable]
    public sealed class TemplateBaselineRepairReceipt
    {
        public string templateId;
        public string templateVersion;
        public string expectedHash;
        public string actualHash;
        public int hashVersion;
        public string repairedAt;
        public string backupPath;
        public List<TemplateBaselineRepairFile> files = new();
    }

    /// <summary>过期 baseline.json 重建回执；只记录清单身份，不包含文件正文。</summary>
    [Serializable]
    public sealed class TemplateBaselineManifestReceipt
    {
        public string templateId;
        public string templateVersion;
        public string expectedHash;
        public string actualHash;
        public int hashVersion;
        public string repairedAt;
        public string baselinePath;
        public string previousTemplateVersion;
        public string previousTreeHash;
        public string treeHash;
        public string reason;
    }

    /// <summary>诊断消息与异常附加数据的统一格式。</summary>
    internal static class EmberTemplateDiagnostics
    {
        #region 内部参数

        internal const string DataDiagnosticCode = "EmberDiagnosticCode";
        internal const string DataArtifact = "EmberDiagnosticArtifact";
        internal const string DataExpectedHash = "EmberExpectedHash";
        internal const string DataActualHash = "EmberActualHash";
        internal const string DataHashVersion = "EmberHashVersion";
        internal const string DataFirstDiff = "EmberFirstDiff";

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal static string Build(string code, string message)
            => "[" + code + "] " + message;

        internal static string DescribeDiff(TemplateTreeDiff diff)
        {
            if (diff == null) return "无法定位";
            var text = new StringBuilder();
            text.Append(diff.path);
            text.Append("（");
            text.Append(diff.kind);
            if (!string.IsNullOrEmpty(diff.expectedHash))
            {
                text.Append("，期望 ");
                text.Append(diff.expectedHash);
            }
            text.Append("，实际 ");
            text.Append(diff.actualHash ?? "<不存在>");
            if (!string.IsNullOrEmpty(diff.expectedGuid) || !string.IsNullOrEmpty(diff.actualGuid))
            {
                text.Append("，GUID 期望 ");
                text.Append(diff.expectedGuid ?? "<无>");
                text.Append("，实际 ");
                text.Append(diff.actualGuid ?? "<无>");
            }
            text.Append("）");
            return text.ToString();
        }

        /// <summary>把诊断结论附加到异常的 Data，便于日志、面板与测试直接读取。</summary>
        internal static T Attach<T>(T exception, TemplateBaselineDiagnosis diagnosis)
            where T : Exception
        {
            if (exception == null || diagnosis == null) return exception;
            exception.Data[DataDiagnosticCode] = diagnosis.diagnosisCode;
            exception.Data[DataArtifact] = diagnosis.artifact;
            exception.Data[DataExpectedHash] = diagnosis.expectedHash;
            exception.Data[DataActualHash] = diagnosis.actualHash;
            exception.Data[DataHashVersion] = diagnosis.hashVersion;
            if (diagnosis.FirstDiff != null)
                exception.Data[DataFirstDiff] = diagnosis.FirstDiff.path;
            return exception;
        }

        #endregion
    }
}
