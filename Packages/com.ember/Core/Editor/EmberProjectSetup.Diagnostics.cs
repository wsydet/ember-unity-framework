// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Basic;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>
    /// 模板与部署基线的只读诊断、基线修复与报告导出。
    /// 诊断只读不写；有 baseline.json 时按逐文件清单分类，无清单时仅能证明"只存在行尾差异"。
    /// </summary>
    public static partial class EmberProjectSetup
    {
        #region 内部参数

        /// <summary>基线修复备份与回执的固定位置（Library 下，不进入版本库、不参与资源导入）。</summary>
        private const string BaselineRepairRoot = "Library/EmberTemplateBaselineRepairs";

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private sealed class CanonicalFile
        {
            internal string RelativePath;
            internal string RawHash;
            internal long Size;
            internal byte[] Normalized;
        }

        [Serializable]
        internal sealed class TemplatePatchReport
        {
            public string generatedAt;
            public string projectRoot;
            public string templateId;
            public string fromVersion;
            public string toVersion;
            public string sourceHash;
            public string baselineHash;
            public string projectHash;
            public List<TemplatePatchReportChange> changes = new();
        }

        [Serializable]
        internal sealed class TemplatePatchReportChange
        {
            public string path;
            public string kind;
            public string unitKind;
            public string recommendedChoice;
            public string choice;
            public List<TemplatePatchReportFile> files = new();
        }

        [Serializable]
        internal sealed class TemplatePatchReportFile
        {
            public string path;
            public string oldHash;
            public string parentHash;
            public string childHash;
        }

        private static string ProjectRootPath() => Directory.GetParent(Application.dataPath).FullName;

        private static EmberTemplateArtifactKind ResolveArtifact(
            EmberTemplateArtifactKind artifact,
            string assetsPath)
        {
            if (artifact != EmberTemplateArtifactKind.Auto) return artifact;
            string normalized = (assetsPath ?? string.Empty).Replace('\\', '/');
            return normalized.IndexOf(DeploymentBaselinePath + "/Assets", StringComparison.OrdinalIgnoreCase) >= 0
                ? EmberTemplateArtifactKind.DeploymentBaseline
                : EmberTemplateArtifactKind.Template;
        }

        private static TemplateBaselineDiagnosis Failure(
            TemplateBaselineDiagnosis diagnosis,
            string code,
            string message,
            string expectedHash = null,
            string actualHash = null)
        {
            diagnosis.diagnosisCode = code;
            diagnosis.message = EmberTemplateDiagnostics.Build(code, message);
            if (expectedHash != null) diagnosis.expectedHash = expectedHash;
            if (actualHash != null) diagnosis.actualHash = actualHash;
            return diagnosis;
        }

        private static List<CanonicalFile> ScanCanonicalFiles(string assetsPath)
        {
            string root = Path.GetFullPath(assetsPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var files = new List<CanonicalFile>();
            foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = path.Substring(root.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace('\\', '/');
                byte[] bytes = File.ReadAllBytes(path);
                string rawHash = EmberContentHash.ComputeFile(relative, bytes, EmberContentHash.CurrentVersion);
                byte[] normalized = null;
                if (EmberContentHash.TryNormalizeText(bytes, out byte[] candidate)
                    && !string.Equals(CryptographyUtils.GetMD5(candidate), rawHash, StringComparison.Ordinal))
                    normalized = candidate;
                files.Add(new CanonicalFile
                {
                    RelativePath = relative,
                    RawHash = rawHash,
                    Size = bytes.Length,
                    Normalized = normalized
                });
            }
            return files;
        }

        private static string ComputeScanTreeHash(IEnumerable<CanonicalFile> files, bool canonical)
        {
            return EmberContentHash.ComputeTree(
                files.Select(file => new KeyValuePair<string, string>(
                    file.RelativePath,
                    canonical && file.Normalized != null
                        ? CryptographyUtils.GetMD5(file.Normalized)
                        : file.RawHash)),
                EmberContentHash.CurrentVersion);
        }

        private static string ClassifyArtifact(EmberTemplateArtifactKind artifact)
            => artifact == EmberTemplateArtifactKind.DeploymentBaseline ? "部署基线" : "模板";

        /// <summary>读取并核对部署记录、基线 metadata 与基线目录；返回 null 表示身份一致。</summary>
        private static TemplateBaselineDiagnosis ReadBaselineIdentity(
            string projectRoot,
            string templateId,
            out DeployedTemplateRecord active,
            out TemplateInfo info,
            out string baselineRoot)
        {
            active = null;
            info = null;
            baselineRoot = Path.Combine(projectRoot, DeploymentBaselinePath);
            var diagnosis = new TemplateBaselineDiagnosis
            {
                templateId = templateId,
                artifact = nameof(EmberTemplateArtifactKind.DeploymentBaseline),
                hashVersion = EmberContentHash.CurrentVersion
            };

            DeployedTemplatesData data;
            try
            {
                data = ReadPatchDeploymentData(projectRoot);
            }
            catch (Exception error)
            {
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    "缺少明确的活动部署记录：" + error.Message);
            }

            active = ResolveActiveDeployment(data);
            if (active == null)
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    "缺少明确的活动部署记录，无法确认应当校验哪一份基线。");
            if (!string.Equals(active.templateId, templateId, StringComparison.Ordinal))
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    $"当前活动模板是 [{active.templateId}]，不是 [{templateId}]。");
            if (string.IsNullOrEmpty(active.contentHash))
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    "部署记录缺少 contentHash，不能校验基线。");

            string metadata = Path.Combine(baselineRoot, "template.json");
            if (!File.Exists(metadata))
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    "部署基线缺失：" + metadata
                    + "。请重新导入部署时的旧原稿（恢复基线），或改走完整部署。", active.contentHash, null);

            try
            {
                info = JsonUtility.FromJson<TemplateInfo>(File.ReadAllText(metadata));
            }
            catch (Exception error)
            {
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    "部署基线 metadata 无法解析：" + error.Message, active.contentHash, null);
            }

            if (info == null || !string.Equals(info.id, active.templateId, StringComparison.Ordinal)
                || !string.Equals(info.version, active.version, StringComparison.Ordinal))
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    $"部署基线身份与部署记录不一致：基线 [{info?.id} {info?.version}]，"
                    + $"记录 [{active.templateId} {active.version}]。请重新导入部署时的旧原稿。",
                    active.contentHash, info?.contentHash);

            if (!string.Equals(info.contentHash, active.contentHash, StringComparison.Ordinal))
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    $"部署基线记录的内容 hash 与部署记录不一致：基线 {info.contentHash}，记录 {active.contentHash}。",
                    active.contentHash, info.contentHash);

            return null;
        }

        /// <summary>不依赖清单的等价证明：内容规范化后整树 hash 等于封存值，即证明差异只在行尾。</summary>
        internal static TemplateBaselineDiagnosis DiagnoseTree(
            string templateId,
            string templateVersion,
            string assetsPath,
            string expectedHash,
            EmberTemplateArtifactKind artifact)
        {
            bool baseline = artifact == EmberTemplateArtifactKind.DeploymentBaseline;
            var diagnosis = new TemplateBaselineDiagnosis
            {
                templateId = templateId,
                templateVersion = templateVersion,
                artifact = artifact.ToString(),
                expectedHash = expectedHash,
                hashVersion = EmberContentHash.CurrentVersion
            };

            if (string.IsNullOrEmpty(expectedHash))
                return Failure(diagnosis, baseline
                        ? EmberTemplateDiagnosticCodes.DeploymentBaselineMissing
                        : EmberTemplateDiagnosticCodes.TemplateContentMismatch,
                    "缺少可用于校验的封存 contentHash，无法判断内容身份。");

            if (!Directory.Exists(assetsPath))
                return Failure(diagnosis, baseline
                        ? EmberTemplateDiagnosticCodes.DeploymentBaselineMissing
                        : EmberTemplateDiagnosticCodes.TemplateContentMismatch,
                    "内容目录不存在：" + assetsPath);

            string actual;
            try
            {
                actual = EmberTemplateInheritanceEngine.ComputeTemplateContentHash(assetsPath);
            }
            catch (Exception error)
            {
                return Failure(diagnosis, baseline
                        ? EmberTemplateDiagnosticCodes.DeploymentBaselineMissing
                        : EmberTemplateDiagnosticCodes.TemplateContentMismatch,
                    "无法读取内容目录：" + error.Message);
            }
            diagnosis.actualHash = actual;

            if (string.Equals(actual, expectedHash, StringComparison.Ordinal))
            {
                diagnosis.ok = true;
                diagnosis.message = $"内容 hash 与封存值一致（hashVersion {diagnosis.hashVersion}）。";
                return diagnosis;
            }

            List<CanonicalFile> files;
            try
            {
                files = ScanCanonicalFiles(assetsPath);
            }
            catch (Exception error)
            {
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                    $"{ClassifyArtifact(artifact)}内容与封存 hash 不一致，且重新读取失败：{error.Message}", null, actual);
            }

            var candidates = files
                .Where(file => file.Normalized != null)
                .OrderBy(file => file.RelativePath, StringComparer.Ordinal)
                .ToList();
            bool provable = string.Equals(
                ComputeScanTreeHash(files, true), expectedHash, StringComparison.Ordinal);

            diagnosis.diffs = candidates.Select(file => new TemplateTreeDiff
            {
                path = file.RelativePath,
                kind = provable ? EmberTemplateDiffKinds.LineEndingOnly : EmberTemplateDiffKinds.Candidate,
                actualHash = file.RawHash,
                size = file.Size
            }).ToList();

            string firstDiff = diagnosis.diffs.Count > 0
                ? EmberTemplateDiagnostics.DescribeDiff(diagnosis.diffs[0])
                : "无法定位（无逐文件清单）";

            if (provable && baseline)
            {
                diagnosis.repairable = true;
                diagnosis.repairKind = EmberTemplateRepairKinds.LineEnding;
                diagnosis.diagnosisCode = EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch;
                diagnosis.message = EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                    $"部署基线 [{templateId}] 与部署记录 hash 不一致：期望 {expectedHash}，实际 {actual}"
                    + $"（hashVersion {diagnosis.hashVersion}）。首个差异：{firstDiff}；"
                    + $"共 {diagnosis.diffs.Count} 个文件仅行尾不同。可执行修复基线的行尾差异，或重新导入旧原稿。");
                return diagnosis;
            }

            diagnosis.repairable = false;
            diagnosis.repairKind = EmberTemplateRepairKinds.None;
            diagnosis.diagnosisCode = baseline
                ? EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable
                : EmberTemplateDiagnosticCodes.TemplateContentMismatch;
            diagnosis.message = EmberTemplateDiagnostics.Build(
                diagnosis.diagnosisCode,
                $"{ClassifyArtifact(artifact)} [{templateId}] 的磁盘内容与封存 contentHash 不一致："
                + $"期望 {expectedHash}，实际 {actual}（hashVersion {diagnosis.hashVersion}）。首个差异：{firstDiff}。"
                + (baseline
                    ? "无法在无逐文件清单时证明仅为行尾差异；请重新导入部署时的旧原稿，或改走完整部署。"
                    : "请检查未记录的模板内容变更，或重新保存并封存模板。"));
            return diagnosis;
        }

        private static void RestoreRepairBackup(string backupPath, IEnumerable<CanonicalFile> candidates, string assetsPath)
        {
            foreach (var file in candidates)
            {
                string backup = Path.Combine(backupPath, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                string target = Path.Combine(assetsPath, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(backup)) File.Copy(backup, target, true);
            }
        }

        private static string RepairReceiptDirectory(string projectRoot)
        {
            string backup = Path.Combine(projectRoot, BaselineRepairRoot,
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(backup);
            return backup;
        }

        /// <summary>重建过期 baseline.json：只写清单与 .gitattributes，不修改 Assets 与部署记录。</summary>
        private static string RepairManifest(string projectRoot, TemplateBaselineDiagnosis diagnosis, string baselineRoot)
        {
            var data = ReadPatchDeploymentData(projectRoot);
            var active = ResolveActiveDeployment(data);
            var state = EmberTemplateBaseline.Read(baselineRoot, active);
            if (state.Status != EmberTemplateBaselineStates.Stale)
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                    "当前 baseline.json 不是可重建的过期缓存，拒绝修复。")), diagnosis);

            string assets = Path.Combine(baselineRoot, "Assets");
            string actual = ComputeTemplateContentHash(assets);
            if (!string.Equals(actual, active.contentHash, StringComparison.Ordinal))
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                    $"基线副本与部署记录 hash 不一致：期望 {active.contentHash}，实际 {actual}；不能重建 manifest。")), diagnosis);

            string backup = RepairReceiptDirectory(projectRoot);
            var manifest = EmberTemplateBaseline.Capture(assets, active);
            EmberTemplateBaseline.Write(baselineRoot, manifest);
            string receiptPath = Path.Combine(backup, "manifest-receipt.json");
            EmberTemplateTransaction.WriteJson(receiptPath, new TemplateBaselineManifestReceipt
            {
                templateId = active.templateId,
                templateVersion = active.version,
                expectedHash = active.contentHash,
                actualHash = actual,
                hashVersion = manifest.hashVersion,
                repairedAt = DateTime.UtcNow.ToString("o"),
                baselinePath = baselineRoot,
                previousTemplateVersion = state.Manifest?.templateVersion,
                previousTreeHash = state.Manifest?.treeHash,
                treeHash = manifest.treeHash,
                reason = state.Error
            });
            return receiptPath;
        }

        /// <summary>
        /// 行尾修复：有 manifest 时逐文件预期 hash 来自清单（身份差异与缺失/多余一律拒绝），
        /// 无 manifest 时保留"规范化后整树 hash 等于记录值"的兼容证明路径。
        /// 修复后整树 hash 必须回到部署记录值，否则整批回滚。
        /// </summary>
        private static string RepairLineEndings(string projectRoot, TemplateBaselineDiagnosis diagnosis,
            string baselineRoot, EmberTemplateBaselineManifest manifest)
        {
            string assets = Path.Combine(baselineRoot, "Assets");
            List<CanonicalFile> files;
            try
            {
                files = ScanCanonicalFiles(assets);
            }
            catch (Exception error)
            {
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                    EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                        "修复前重新读取基线失败：" + error.Message)), diagnosis);
            }

            string actualBefore = ComputeScanTreeHash(files, false);
            if (!string.Equals(actualBefore, diagnosis.actualHash, StringComparison.Ordinal))
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                    EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                        "诊断后基线内容再次变化，请重新诊断再修复。")), diagnosis);

            var candidates = new List<CanonicalFile>();
            if (manifest == null)
            {
                candidates = files
                    .Where(file => file.Normalized != null)
                    .OrderBy(file => file.RelativePath, StringComparer.Ordinal)
                    .ToList();
            }
            else
            {
                var expected = new Dictionary<string, EmberTemplateBaselineFile>(StringComparer.Ordinal);
                foreach (var file in manifest.files) expected[file.path] = file;
                var byPath = new Dictionary<string, CanonicalFile>(StringComparer.Ordinal);
                foreach (var file in files) byPath[file.RelativePath] = file;
                foreach (var diff in diagnosis.diffs
                             .Where(diff => diff.kind == EmberTemplateDiffKinds.LineEndingOnly)
                             .OrderBy(diff => diff.path, StringComparer.Ordinal))
                {
                    if (!byPath.TryGetValue(diff.path, out var file) || file.Normalized == null)
                        throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                            EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                                "文件已不是可证明的纯行尾差异：" + diff.path)), diagnosis);
                    string normalizedHash = CryptographyUtils.GetMD5(file.Normalized);
                    if (!string.Equals(normalizedHash, expected[diff.path].hash, StringComparison.Ordinal))
                        throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                            EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                                "规范化后的内容与 manifest 记录不符：" + diff.path)), diagnosis);
                    candidates.Add(file);
                }
            }

            if (candidates.Count == 0)
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                    EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                        "没有可修复的行尾差异。")), diagnosis);

            string backup = RepairReceiptDirectory(projectRoot);
            var receipt = new TemplateBaselineRepairReceipt
            {
                templateId = diagnosis.templateId,
                templateVersion = diagnosis.templateVersion,
                expectedHash = diagnosis.expectedHash,
                actualHash = diagnosis.actualHash,
                hashVersion = diagnosis.hashVersion,
                repairedAt = DateTime.UtcNow.ToString("o"),
                backupPath = backup
            };

            try
            {
                foreach (var file in candidates)
                {
                    string source = Path.Combine(assets, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                    string target = Path.Combine(backup, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(source, target, true);
                    receipt.files.Add(new TemplateBaselineRepairFile
                    {
                        path = file.RelativePath,
                        oldHash = file.RawHash,
                        newHash = CryptographyUtils.GetMD5(file.Normalized),
                        size = file.Size
                    });
                }

                foreach (var file in candidates)
                {
                    string target = Path.Combine(assets, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                    File.WriteAllBytes(target, file.Normalized);
                }

                string repaired = ComputeScanTreeHash(ScanCanonicalFiles(assets), false);
                if (!string.Equals(repaired, diagnosis.expectedHash, StringComparison.Ordinal))
                    throw new InvalidDataException(
                        $"修复后整树 hash 仍与部署记录不一致：期望 {diagnosis.expectedHash}，实际 {repaired}。");
            }
            catch (Exception error)
            {
                try { RestoreRepairBackup(backup, candidates, assets); }
                catch (Exception restoreError)
                {
                    throw new AggregateException(
                        "基线行尾修复失败，且自动恢复未能完整还原；请保留备份目录并人工检查：" + backup,
                        error, restoreError);
                }
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                    EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                        "基线行尾修复失败，已恢复原文件：" + error.Message)), diagnosis);
            }

            string receiptPath = Path.Combine(backup, "repair-receipt.json");
            EmberTemplateTransaction.WriteJson(receiptPath, receipt);
            EmberTemplateBaseline.EnsureGitAttributes(baselineRoot);
            return receiptPath;
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>诊断当前部署基线（只读）：返回是否一致、hash 版本、首个差异与可修复性。</summary>
        public static TemplateBaselineDiagnosis DiagnoseTemplateBaseline(string templateId)
            => DiagnoseTemplateBaseline(ProjectRootPath(), templateId);

        internal static TemplateBaselineDiagnosis DiagnoseTemplateBaseline(string projectRoot, string templateId)
        {
            var identity = ReadBaselineIdentity(projectRoot, templateId, out var active, out var info, out string baselineRoot);
            if (identity != null) return identity;

            var diagnosis = new TemplateBaselineDiagnosis
            {
                templateId = info.id,
                templateVersion = info.version,
                artifact = nameof(EmberTemplateArtifactKind.DeploymentBaseline),
                expectedHash = active.contentHash,
                hashVersion = EmberContentHash.CurrentVersion
            };

            string assets = Path.Combine(baselineRoot, "Assets");
            var state = EmberTemplateBaseline.Read(baselineRoot, active);
            diagnosis.manifestStatus = state.Status;

            if (!Directory.Exists(assets))
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    "部署基线内容目录缺失：" + assets
                    + "。manifest 不能单独提供比较内容（压缩基线属后续版本）；请重新导入部署时的旧原稿（恢复基线），或改走完整部署。",
                    active.contentHash, null);

            if (state.Status == EmberTemplateBaselineStates.UnsupportedVersion)
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.HashVersionUnsupported, state.Error,
                    active.contentHash, null);

            if (state.Status == EmberTemplateBaselineStates.Corrupt
                || state.Status == EmberTemplateBaselineStates.Inconsistent)
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                    "部署基线 manifest 不可信：" + state.Error
                    + "。已拒绝使用该 manifest；请重新导入部署时的旧原稿，或重新记录基线。",
                    active.contentHash, state.Manifest?.treeHash);

            if (state.Status == EmberTemplateBaselineStates.Missing)
            {
                var legacy = DiagnoseTree(info.id, info.version, assets, active.contentHash,
                    EmberTemplateArtifactKind.DeploymentBaseline);
                legacy.manifestStatus = EmberTemplateBaselineStates.Missing;
                if (legacy.ok)
                    legacy.message += "（legacy 基线：无 baseline.json 逐文件清单；可转写 manifest 获得逐文件诊断与修复，不修改 Assets。）";
                return legacy;
            }

            List<TemplateTreeDiff> diffs;
            string actual;
            try
            {
                diffs = EmberTemplateBaseline.CompareToAssets(state.Manifest, assets, out actual);
            }
            catch (Exception error)
            {
                return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                    "读取部署基线内容失败：" + error.Message, active.contentHash, null);
            }

            diagnosis.actualHash = actual;
            diagnosis.diffs = diffs;
            diagnosis.hashVersion = state.Manifest.hashVersion;
            bool treeMatchesRecord = string.Equals(actual, active.contentHash, StringComparison.Ordinal);
            string firstDiff = diffs.Count > 0 ? EmberTemplateDiagnostics.DescribeDiff(diffs[0]) : "无法定位";
            string counts = EmberTemplateBaseline.Summarize(diffs);

            if (state.Status == EmberTemplateBaselineStates.Stale)
            {
                if (!treeMatchesRecord)
                    return Failure(diagnosis, EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                        $"部署基线的 baseline.json 已过期（{state.Error}），且基线副本与部署记录 hash 不一致："
                        + $"期望 {active.contentHash}，实际 {actual}（hashVersion {diagnosis.hashVersion}）。"
                        + $"首个差异：{firstDiff}；分类：{counts}。不能据此重建 manifest；请先修复基线或重新导入旧原稿。",
                        active.contentHash, actual);

                diagnosis.diagnosisCode = EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch;
                diagnosis.repairable = true;
                diagnosis.repairKind = EmberTemplateRepairKinds.Manifest;
                // 过期清单的逐文件差异不可信，不作为诊断结论输出。
                diagnosis.diffs = new List<TemplateTreeDiff>();
                diagnosis.message = EmberTemplateDiagnostics.Build(diagnosis.diagnosisCode,
                    $"部署基线的 baseline.json 与部署记录不一致（{state.Error}）。按过期缓存处理："
                    + $"基线副本与记录 hash 一致（{active.contentHash}，hashVersion {diagnosis.hashVersion}），"
                    + "可重建 manifest；不修改 Assets、不改部署记录。");
                return diagnosis;
            }

            if (treeMatchesRecord && diffs.Count == 0)
            {
                diagnosis.ok = true;
                diagnosis.message = $"部署基线与部署记录一致（manifest 逐文件核对通过，hashVersion {diagnosis.hashVersion}）。";
                return diagnosis;
            }

            bool onlyLineEnding = diffs.Count > 0
                && diffs.All(diff => diff.kind == EmberTemplateDiffKinds.LineEndingOnly);
            bool onlyIdentity = diffs.Count > 0
                && diffs.All(diff => diff.kind == EmberTemplateDiffKinds.IdentityOnly);
            if (onlyLineEnding)
            {
                diagnosis.repairable = true;
                diagnosis.repairKind = EmberTemplateRepairKinds.LineEnding;
                diagnosis.diagnosisCode = EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch;
                diagnosis.message = EmberTemplateDiagnostics.Build(diagnosis.diagnosisCode,
                    $"部署基线 [{info.id}] 与部署记录 hash 不一致：期望 {active.contentHash}，实际 {actual}"
                    + $"（hashVersion {diagnosis.hashVersion}）。首个差异：{firstDiff}；"
                    + $"共 {diffs.Count} 个文件仅行尾不同。可按 manifest 逐文件修复行尾差异；修复后整树 hash 必须回到记录值。");
                return diagnosis;
            }

            diagnosis.repairable = false;
            diagnosis.repairKind = EmberTemplateRepairKinds.None;
            diagnosis.diagnosisCode = EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable;
            diagnosis.message = EmberTemplateDiagnostics.Build(diagnosis.diagnosisCode,
                $"部署基线 [{info.id}] 与部署记录 hash 不一致：期望 {active.contentHash}，实际 {actual}"
                + $"（hashVersion {diagnosis.hashVersion}）。首个差异：{firstDiff}；分类：{counts}。"
                + (onlyIdentity
                    ? "仅身份差异（.meta GUID）本版本只报告、不自动改写；引用检查与自动回写随后续版本提供。"
                    : "缺失/多余/内容变化不可自愈；")
                + "需重新导入部署时旧原稿，或改走完整部署。");
            return diagnosis;
        }

        /// <summary>诊断包内模板原稿（只读）；用于区分"模板包坏了"与"基线坏了"。</summary>
        public static TemplateBaselineDiagnosis DiagnoseTemplateSource(string templateId)
        {
            string packagePath = GetResolvedPath(PACKAGE)
                ?? throw new InvalidOperationException($"包 [{PACKAGE}] 未安装。");
            var info = ReadTemplateJson(packagePath, templateId)
                ?? throw new InvalidOperationException($"模板 [{templateId}] 不存在或元数据损坏。");
            string assets = Path.Combine(packagePath, "Templates~", templateId, "Assets");
            return DiagnoseTree(info.id, info.version, assets, info.contentHash,
                EmberTemplateArtifactKind.Template);
        }

        /// <summary>
        /// 修复部署基线：过期清单按副本与记录重建；行尾差异按 manifest 逐文件修复（无清单时退回整树等价证明）。
        /// 先在备份目录留下原始字节与回执，修复后整树 hash 必须回到部署记录的封存值，否则整批恢复。
        /// </summary>
        public static string RepairTemplateDeploymentBaseline(string templateId)
            => RepairTemplateDeploymentBaseline(ProjectRootPath(), templateId);

        internal static string RepairTemplateDeploymentBaseline(string projectRoot, string templateId)
        {
            var diagnosis = DiagnoseTemplateBaseline(projectRoot, templateId);
            if (diagnosis.ok)
                throw new InvalidDataException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                    "部署基线当前与部署记录一致，无需修复。"));
            if (!diagnosis.repairable || diagnosis.repairKind == EmberTemplateRepairKinds.None)
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(diagnosis.message), diagnosis);

            string baselineRoot = Path.Combine(projectRoot, DeploymentBaselinePath);
            if (diagnosis.repairKind == EmberTemplateRepairKinds.Manifest)
                return RepairManifest(projectRoot, diagnosis, baselineRoot);

            EmberTemplateBaselineManifest manifest = null;
            if (!diagnosis.ManifestMissing)
            {
                var data = ReadPatchDeploymentData(projectRoot);
                var state = EmberTemplateBaseline.Read(baselineRoot, ResolveActiveDeployment(data));
                if (!state.Fresh)
                    throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                        EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                            "当前 baseline.json 不是有效清单，请重新诊断后再修复。")), diagnosis);
                manifest = state.Manifest;
            }
            return RepairLineEndings(projectRoot, diagnosis, baselineRoot, manifest);
        }

        /// <summary>
        /// 把 legacy 基线转写为 baseline.json：先证明副本整树 hash 等于部署记录，再写清单与基线目录 .gitattributes。
        /// 只写清单，不修改 Assets、不改部署记录、不推进模板版本。
        /// </summary>
        public static string TranscribeTemplateDeploymentBaseline(string templateId)
            => TranscribeTemplateDeploymentBaseline(ProjectRootPath(), templateId);

        internal static string TranscribeTemplateDeploymentBaseline(string projectRoot, string templateId)
        {
            var identity = ReadBaselineIdentity(projectRoot, templateId, out var active, out var info, out string baselineRoot);
            if (identity != null)
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(identity.message), identity);

            var state = EmberTemplateBaseline.Read(baselineRoot, active);
            if (state.Fresh)
                throw new InvalidOperationException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                    "部署基线已有与部署记录一致的 baseline.json，无需转写。"));

            string assets = Path.Combine(baselineRoot, "Assets");
            var diagnosis = DiagnoseTree(info.id, info.version, assets, active.contentHash,
                EmberTemplateArtifactKind.DeploymentBaseline);
            if (!diagnosis.ok)
                throw EmberTemplateDiagnostics.Attach(new InvalidDataException(
                    EmberTemplateDiagnostics.Build(EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                        "基线内容与部署记录不一致，拒绝转写 manifest（未修改任何文件）：" + diagnosis.message)), diagnosis);

            var manifest = EmberTemplateBaseline.Capture(assets, info, active.frameworkVersion, active.contentHash);
            return EmberTemplateBaseline.Write(baselineRoot, manifest);
        }

        /// <summary>导出当前补丁计划的只读报告（JSON 字符串，不写盘）。</summary>
        public static string ExportTemplatePatchReport(
            TemplatePatchPlan plan,
            IDictionary<string, TemplateConflictChoice> resolutions = null)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var report = new TemplatePatchReport
            {
                generatedAt = DateTime.UtcNow.ToString("o"),
                projectRoot = plan.ProjectRoot,
                templateId = plan.TemplateId,
                fromVersion = plan.FromVersion,
                toVersion = plan.ToVersion,
                sourceHash = plan.SourceHash,
                baselineHash = plan.BaselineHash,
                projectHash = plan.ProjectHash
            };
            foreach (var change in plan.Changes)
            {
                var entry = new TemplatePatchReportChange
                {
                    path = change.UnitPath,
                    kind = change.Kind.ToString(),
                    unitKind = change.UnitKind.ToString(),
                    recommendedChoice = change.RecommendedChoice.ToString()
                };
                if (resolutions != null && resolutions.TryGetValue(change.UnitPath, out var choice))
                    entry.choice = choice.ToString();
                foreach (var file in change.Files)
                    entry.files.Add(new TemplatePatchReportFile
                    {
                        path = file.RelativePath,
                        oldHash = file.OldHash,
                        parentHash = file.ParentHash,
                        childHash = file.ChildHash
                    });
                report.changes.Add(entry);
            }
            return JsonUtility.ToJson(report, true);
        }

        #endregion
    }
}
