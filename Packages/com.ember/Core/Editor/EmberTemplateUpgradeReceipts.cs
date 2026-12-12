// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>回执中的单文件 hash 三元组；只记录 hash，不写文件正文。</summary>
    [Serializable]
    internal sealed class TemplateUpgradeReceiptFile
    {
        public string path;
        public string oldHash;
        public string parentHash;
        public string childHash;
    }

    /// <summary>回执中的单个变更单元及其自动决策/用户选择。</summary>
    [Serializable]
    internal sealed class TemplateUpgradeReceiptChange
    {
        public string path;
        public string kind;
        public string unitKind;
        public string recommendedChoice;
        public string choice;

        /// <summary>稳定理由码（IdentityDrift / GeneratedKept / SeededKept 等）。</summary>
        public string reasonCode;
        public List<TemplateUpgradeReceiptFile> files = new();
    }

    /// <summary>升级预览/应用回执（.utmp/ember-upgrade/《yyyyMMdd-HHmmss》/preview.json|apply.json）。</summary>
    [Serializable]
    internal sealed class TemplateUpgradeReceipt
    {
        public string phase;
        public string generatedAt;
        public string projectRoot;
        public string frameworkVersion;
        public string templateId;
        public string fromVersion;
        public string toVersion;
        public string sourceHash;
        public string baselineHash;
        public string projectHash;
        public int hashVersion;

        /// <summary>预览时的组合失效指纹；应用成功后写入 apply.json，可与重新预览结果对照。</summary>
        public string staleToken;
        public string baselineManifest;
        public string result;
        public string error;
        public int writtenFiles;
        public double durationSeconds;
        public int totalChanges;
        public int conflicts;
        public int autoDecisions;
        public int pendingDecisions;
        public List<string> automaticChoices = new();
        public List<string> userChoices = new();
        public List<TemplateUpgradeReceiptChange> changes = new();
    }

    /// <summary>预览/应用回执落盘；回执是可复核证据，写盘失败只告警，不改变升级结果。</summary>
    internal static class EmberTemplateUpgradeReceipts
    {
        #region 内部参数

        /// <summary>回执根目录；.utmp/ 已被项目 .gitignore 忽略。</summary>
        internal const string ReceiptRoot = ".utmp/ember-upgrade";

        internal const string PreviewFileName = "preview.json";
        internal const string ApplyFileName = "apply.json";
        internal const string ConflictLogFileName = "conflict-log.md";

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private static string ReceiptDirectory(string projectRoot)
        {
            string root = Path.Combine(projectRoot, ReceiptRoot.Replace('/', Path.DirectorySeparatorChar));
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            string directory = Path.Combine(root, stamp);
            if (Directory.Exists(directory))
                directory = Path.Combine(root, stamp + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void WriteJson(string path, object value)
            => File.WriteAllText(path, JsonUtility.ToJson(value, true), new UTF8Encoding(false));

        private static EmberTemplateBaselineManifest ReadManifest(TemplatePatchPlan plan)
        {
            try
            {
                string path = Path.Combine(plan.ProjectRoot, EmberProjectSetup.DeploymentBaselinePath,
                    EmberTemplateBaseline.ManifestFileName);
                return File.Exists(path)
                    ? JsonUtility.FromJson<EmberTemplateBaselineManifest>(File.ReadAllText(path))
                    : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static int ResolveHashVersion(EmberTemplateBaselineManifest manifest)
            => manifest != null && manifest.hashVersion > 0
                ? manifest.hashVersion
                : EmberContentHash.CurrentVersion;

        private static TemplateUpgradeReceipt Build(TemplatePatchPlan plan, string phase, TemplateInfo template)
        {
            var manifest = ReadManifest(plan);
            var receipt = new TemplateUpgradeReceipt
            {
                phase = phase,
                generatedAt = DateTime.UtcNow.ToString("o"),
                projectRoot = Path.GetFullPath(plan.ProjectRoot),
                frameworkVersion = string.IsNullOrEmpty(template?.frameworkVersion)
                    ? EmberProjectSetup.GetFrameworkVersion()
                    : template.frameworkVersion,
                templateId = plan.TemplateId,
                fromVersion = plan.FromVersion,
                toVersion = plan.ToVersion,
                sourceHash = plan.SourceHash,
                baselineHash = plan.BaselineHash,
                projectHash = plan.ProjectHash,
                hashVersion = plan.HashVersion > 0 ? plan.HashVersion : ResolveHashVersion(manifest),
                staleToken = plan.StaleToken,
                baselineManifest = manifest == null ? EmberTemplateBaselineStates.Missing : "Manifest"
            };

            foreach (var change in plan.Changes)
            {
                var entry = new TemplateUpgradeReceiptChange
                {
                    path = change.UnitPath,
                    kind = change.Kind.ToString(),
                    unitKind = change.UnitKind.ToString(),
                    recommendedChoice = change.RecommendedChoice.ToString(),
                    reasonCode = EmberTemplateOwnership.ReasonCode(change.Kind)
                };
                foreach (var file in change.Files)
                    entry.files.Add(new TemplateUpgradeReceiptFile
                    {
                        path = file.RelativePath,
                        oldHash = file.OldHash,
                        parentHash = file.ParentHash,
                        childHash = file.ChildHash
                    });
                receipt.changes.Add(entry);
                receipt.totalChanges++;
                if (change.IsConflict)
                {
                    receipt.conflicts++;
                    receipt.pendingDecisions++;
                }
                else
                {
                    receipt.autoDecisions++;
                    receipt.automaticChoices.Add(
                        change.UnitPath + "=" + change.RecommendedChoice
                        + "（" + EmberTemplateOwnership.ReasonCode(change.Kind) + "）");
                }
            }
            return receipt;
        }

        private static string BuildConflictLog(TemplatePatchPlan plan,
            IDictionary<string, TemplateConflictChoice> resolutions, TemplateUpgradeReceipt receipt)
        {
            var header = new StringBuilder();
            header.AppendLine("# Ember 模板升级冲突日志");
            header.AppendLine();
            header.AppendLine("- 回执时间 UTC: " + receipt.generatedAt);
            header.AppendLine("- 模板: " + receipt.templateId + " " + receipt.fromVersion + " -> " + receipt.toVersion);
            header.AppendLine("- hashVersion: " + receipt.hashVersion);
            header.AppendLine("- 基线清单: " + receipt.baselineManifest);
            header.AppendLine("- 自动决策: " + receipt.autoDecisions + "；需决策: " + receipt.pendingDecisions);
            header.AppendLine("- 写入文件数: " + receipt.writtenFiles);
            header.AppendLine("- 结果: " + receipt.result);
            header.AppendLine();
            header.AppendLine(EmberProjectSetup.BuildTemplatePatchConflictLog(plan, resolutions));
            return header.ToString();
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>写预览回执；失败返回 null，不影响预览结果。</summary>
        internal static string TryWritePreview(TemplatePatchPlan plan, TemplateInfo template)
        {
            try { return WritePreview(plan, template); }
            catch (Exception error)
            {
                EmberDebug.LogWarning(LogTags.CoreEditor, "模板升级预览回执写入失败：" + error.Message);
                return null;
            }
        }

        internal static string WritePreview(TemplatePatchPlan plan, TemplateInfo template)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var receipt = Build(plan, "preview", template);
            string directory = ReceiptDirectory(plan.ProjectRoot);
            string path = Path.Combine(directory, PreviewFileName);
            WriteJson(path, receipt);
            return path;
        }

        /// <summary>写应用回执与冲突日志；失败返回 null，不影响应用结果。</summary>
        internal static string TryWriteApply(TemplatePatchPlan plan, TemplateInfo template,
            IDictionary<string, TemplateConflictChoice> resolutions, int writtenFiles, TimeSpan duration,
            Exception operationError)
        {
            try
            {
                var receipt = Build(plan, "apply", template);
                receipt.result = operationError == null ? "succeeded" : "failed";
                receipt.error = operationError?.Message;
                receipt.writtenFiles = writtenFiles;
                receipt.durationSeconds = Math.Round(duration.TotalSeconds, 3);
                if (resolutions != null)
                {
                    foreach (var resolution in resolutions.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        receipt.userChoices.Add(resolution.Key + "=" + resolution.Value);
                    foreach (var entry in receipt.changes)
                        if (resolutions.TryGetValue(entry.path, out var choice))
                            entry.choice = choice.ToString();
                }

                string directory = ReceiptDirectory(plan.ProjectRoot);
                string path = Path.Combine(directory, ApplyFileName);
                WriteJson(path, receipt);
                File.WriteAllText(Path.Combine(directory, ConflictLogFileName),
                    BuildConflictLog(plan, resolutions, receipt), new UTF8Encoding(false));
                return path;
            }
            catch (Exception receiptError)
            {
                EmberDebug.LogWarning(LogTags.CoreEditor, "模板升级应用回执写入失败：" + receiptError.Message);
                return null;
            }
        }

        #endregion
    }
}
