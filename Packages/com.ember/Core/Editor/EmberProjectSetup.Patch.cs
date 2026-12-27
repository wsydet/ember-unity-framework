// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using File = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using System.Linq;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>消费端补丁预览；指纹绑定三方内容与部署记录，应用前必须重新核对。</summary>
    public sealed class TemplatePatchPlan
    {
        #region 内部参数
        public string TemplateId { get; internal set; }
        public string FromVersion { get; internal set; }
        public string ToVersion { get; internal set; }
        public IReadOnlyList<TemplateChange> Changes { get; internal set; }
        internal string SourceHash, ProjectHash, BaselineHash, RecordJson, TemplateJson;
        internal string ProjectRoot, SourceAssets;
        internal EmberSceneMigration Migration;
        internal LegacySceneProtection ProtectedScenes;
        internal EmberTemplateRawTree ParentSnapshotRaw;
        internal string ParentSnapshot => Path.Combine(Path.GetDirectoryName(SourceAssets),"ParentSnapshot~","Assets");
        internal void VerifySceneInputs()
        {
            ParentSnapshotRaw?.Verify(ParentSnapshot);
            if (ProtectedScenes==null) return;
            ProtectedScenes.Verify(Path.Combine(ProjectRoot,"Assets"));
            EmberSceneMigration.Guard(ProtectedScenes.context,EmberSceneModeService.Context());
        }
        public string MigrationPreview => Migration?.Message;
        internal EmberTemplateRawTree SourceRaw, BaselineRaw, RecordRaw, SourceMetadataRaw;
        internal string SourceMetadataPath => Path.Combine(Path.GetDirectoryName(SourceAssets), "template.json");
        internal EmberTemplateRawTree[] ProjectRaw;
        internal string[] SidecarPaths;
        internal EmberTemplateRawTree[] SidecarRaw;

        /// <summary>预览时受管五根的 stat 指纹（相对项目根的路径 → 长度:最后写入时间）。</summary>
        internal SortedDictionary<string, string> StatFingerprint;

        /// <summary>预览时的组合失效指纹：stat 指纹 + 基线/记录 hash + 包版本 + 模板 hash。</summary>
        internal string StaleToken;

        /// <summary>预览使用的 hash 算法版本；换版本后旧计划不可提交。</summary>
        internal int HashVersion;
        #endregion
    }

    public static partial class EmberProjectSetup
    {
        #region 内部参数
        // 持久、可提交版本控制，不放在 Library/Temp，也不进入 Unity 资源导入或模板覆盖范围。
        internal const string DeploymentBaselinePath = "ProjectSettings/EmberTemplateBaseline~";
        #endregion

        // --------------------------------------------------------

        #region 内部方法
        private static DeployedTemplatesData ReadPatchDeploymentData(string projectRoot)
        {
            string path = Path.Combine(projectRoot, DeployedRecordsPath);
            var data = File.Exists(path)
                ? JsonUtility.FromJson<DeployedTemplatesData>(File.ReadAllText(path)) : null;
            if (data?.records == null || ResolveActiveDeployment(data) == null)
                throw new InvalidDataException("缺少明确的活动部署记录，请先确认模板身份。");
            return data;
        }

        private static void ValidatePatchVersion(DeployedTemplateRecord active, TemplateInfo template)
        {
            if (active.templateId != template.id)
                throw new InvalidOperationException("增量更新只能用于当前活动模板。");
            if (!IsForwardTemplatePatch(active.version, template.version))
                throw new InvalidOperationException("增量更新要求 major.minor 相同且 patch 递增；前两位变化请先保护本地改动，再完整部署。");
            if (string.IsNullOrEmpty(template.contentHash) || template.contentHash != template.versionedContentHash)
                throw new InvalidOperationException("增量更新只能使用已 Bump 封存的模板。");
        }

        internal static string ValidateDeploymentBaseline(string projectRoot, DeployedTemplateRecord active)
        {
            string root = Path.Combine(projectRoot, DeploymentBaselinePath);
            EmberTemplateTransaction.ValidateDirectorySafety(root);
            string metadata = Path.Combine(root, "template.json");
            var info = File.Exists(metadata) ? JsonUtility.FromJson<TemplateInfo>(File.ReadAllText(metadata)) : null;
            if (info == null || info.id != active.templateId || info.version != active.version
                || string.IsNullOrEmpty(active.contentHash) || info.contentHash != active.contentHash)
                throw new InvalidDataException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    $"部署基线缺失或身份不匹配：基线 [{info?.id} {info?.version} {info?.contentHash}]，"
                    + $"记录 [{active.templateId} {active.version} {active.contentHash}]。"
                    + "请导入部署时旧版本模板的 Assets，不能用当前业务文件代替原稿。"));
            string assets = Path.Combine(root, "Assets");
            var state = EmberTemplateBaseline.Read(root, active);
            if (state.Status == EmberTemplateBaselineStates.Inconsistent || state.Status == EmberTemplateBaselineStates.Corrupt)
                throw new InvalidDataException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch, state.Error));
            // 有清单时用逐文件分类（仅行尾/仅身份/缺失/多余/内容变化）；无清单时退回等价证明。
            var diagnosis = DiagnoseTemplateBaseline(projectRoot, active.templateId);
            if (!diagnosis.ok)
                throw EmberTemplateDiagnostics.Attach(
                    new InvalidOperationException(diagnosis.message + "（操作：部署基线校验）"), diagnosis);
            return assets;
        }

        private static void AddDeploymentBaseline(List<TemplateTransactionTarget> targets, string stageRoot,
            string projectRoot, string sourceAssets, TemplateInfo template)
        {
            string staged = Path.Combine(stageRoot, "Baseline");
            string stagedAssets = Path.Combine(staged, "Assets");
            EmberTemplateTransaction.CopyDirectory(sourceAssets, stagedAssets);
            EnsureStoredContentMatchesMetadata(template, stagedAssets, "基线暂存",
                EmberTemplateArtifactKind.DeploymentBaseline);
            EmberTemplateTransaction.WriteTemplateJson(Path.Combine(staged, "template.json"), template);
            // 首次部署、同模板补丁应用与恢复旧原稿都写盘点；hashVersion 只写在 baseline.json，不改 template.json。
            EmberTemplateBaseline.Write(staged, EmberTemplateBaseline.Capture(stagedAssets, template));
            targets.Add(new TemplateTransactionTarget(staged, Path.Combine(projectRoot, DeploymentBaselinePath)));
        }

        // 只比较实际由部署器管理的内容；头标记不是业务变化，统一到固定值后分类。
        private static void CopyPatchAssets(string sourceAssets, string destination, bool normalizeMarkers,
            Action<string> beforeNormalizeForTest = null, Action<string, string> copiedForTest = null)
        {
            Directory.CreateDirectory(destination);
            foreach (string relative in TemplateDirNames)
            {
                string source = Path.Combine(sourceAssets, relative);
                if (Directory.Exists(source))
                    EmberTemplateTransaction.CopyDirectory(source, Path.Combine(destination, relative), copiedForTest);
                else if (File.Exists(source))
                    throw new InvalidDataException("模板管理目录被文件占用：" + relative);
            }
            if (!normalizeMarkers) return;
            foreach (string file in Directory.GetFiles(destination, "*", SearchOption.AllDirectories))
                if (!IsSkillSourcePath(RelativePath(destination, file), EmberAISkillInstaller.TemplateSourceDirectory))
                {
                    beforeNormalizeForTest?.Invoke(file);
                    RewriteVersionMarkerStrict(file, "0.0.0", "0.0.0");
                }
        }

        private static string PatchProjectHash(string projectRoot)
        {
            var hashes = new List<string>();
            foreach (string relative in TemplateDirNames)
            {
                string path = Path.Combine(projectRoot, "Assets", relative);
                EmberTemplateTransaction.ValidateDirectorySafety(path);
                if (File.Exists(path)) throw new InvalidDataException("模板管理目录被文件占用：" + relative);
                hashes.Add(relative + ":" + (Directory.Exists(path) ? ComputeTemplateContentHash(path) : "<missing>"));
            }
            return string.Join("\n", hashes);
        }

        internal static void BindPatchSourceMetadata(TemplatePatchPlan plan)
        {
            string path = plan.SourceMetadataPath;
            plan.SourceMetadataRaw = EmberTemplateRawTree.Capture(path);
            if (!File.Exists(path)) throw PatchStaleError("包内模板元数据缺失：" + path);
            var disk = JsonUtility.FromJson<TemplateInfo>(File.ReadAllText(path));
            if (plan.TemplateJson != JsonUtility.ToJson(EmberTemplateInheritanceEngine.Clone(disk)))
                throw PatchStaleError("包内模板元数据与预览对象不符：" + path);
            VerifyPatchSourceMetadata(plan);
        }

        internal static void VerifyPatchSourceMetadata(TemplatePatchPlan plan)
        {
            if (plan.SourceMetadataRaw != null)
                VerifyPatchRaw(plan.SourceMetadataRaw, plan.SourceMetadataPath, "包内模板元数据 template.json");
        }

        private static void ValidatePatchPlan(TemplatePatchPlan plan, TemplateInfo template)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            plan.VerifySceneInputs();
            if (plan.HashVersion > 0 && plan.HashVersion != EmberContentHash.CurrentVersion)
                throw PatchStaleError("hashVersion 由 " + plan.HashVersion + " 变为 " + EmberContentHash.CurrentVersion);

            // 先做便宜的 stat 级判定：能定位到首个变化并直接给出可操作错误，不用整树重算。
            string stale = DescribeTemplatePatchStaleness(plan);
            if (stale != null) throw PatchStaleError(stale);

            // 以下仍是权威 guard：字节级原始树 + 身份 + 基线校验，防止 stat 被伪造或时间戳未变。
            VerifyPatchSourceMetadata(plan);
            VerifyPatchRaw(plan.SourceRaw, plan.SourceAssets, "包内模板");
            VerifyPatchRaw(plan.BaselineRaw, Path.Combine(plan.ProjectRoot, DeploymentBaselinePath), "部署基线目录");
            VerifyPatchRaw(plan.RecordRaw, Path.Combine(plan.ProjectRoot, DeployedRecordsPath), "部署记录");
            if (plan.ProjectRaw != null)
                for (int i = 0; i < TemplateDirNames.Length; i++)
                    VerifyPatchRaw(plan.ProjectRaw[i],
                        Path.Combine(plan.ProjectRoot, "Assets", TemplateDirNames[i]), "本地 " + TemplateDirNames[i]);
            if (plan.SidecarRaw != null)
                for (int i = 0; i < plan.SidecarRaw.Length; i++)
                    VerifyPatchRaw(plan.SidecarRaw[i], plan.SidecarPaths[i], "本地 " + RelativePath(plan.ProjectRoot, plan.SidecarPaths[i]));

            var data = ReadPatchDeploymentData(plan.ProjectRoot);
            var active = ResolveActiveDeployment(data);
            ValidatePatchVersion(active, template);
            string baseline = ValidateDeploymentBaseline(plan.ProjectRoot, active);
            EnsureStoredContentMatchesMetadata(template, plan.SourceAssets, "增量更新");
            string firstChange = null;
            if (plan.TemplateId != template.id)
                firstChange = "模板身份 " + plan.TemplateId + " → " + template.id;
            else if (plan.FromVersion != active.version)
                firstChange = "已部署版本 " + plan.FromVersion + " → " + active.version;
            else if (plan.ToVersion != template.version)
                firstChange = "包内模板版本 " + plan.ToVersion + " → " + template.version;
            else if (plan.SourceHash != template.contentHash)
                firstChange = "包内模板内容 hash";
            else if (plan.TemplateJson != JsonUtility.ToJson(template))
                firstChange = "包内模板元数据 template.json";
            else if (plan.RecordJson != JsonUtility.ToJson(data))
                firstChange = "部署记录 " + DeployedRecordsPath;
            else if (plan.BaselineHash != ComputeTemplateContentHash(baseline))
                firstChange = "部署基线内容（" + DeploymentBaselinePath + "）";
            else if (plan.ProjectHash != PatchProjectHash(plan.ProjectRoot))
                firstChange = "本地受管目录内容";
            if (firstChange != null) throw PatchStaleError(firstChange);
        }

        /// <summary>统一的可操作过期错误：EMB-2107 + 首个变化 + 已写入 0 个文件。</summary>
        private static IOException PatchStaleError(string firstChange)
        {
            return new IOException(EmberTemplateDiagnostics.Build(
                EmberTemplateDiagnosticCodes.PreviewStale,
                $"预览已过期：{firstChange}；已写入 0 个文件。请重新预览增量更新。"));
        }

        /// <summary>
        /// 只读判定预览是否过期：返回首个变化说明，未过期返回 null。
        /// 只做 stat 级指纹与部署记录比对，不写盘、不重算整树 hash；提交期 guard 仍是权威。
        /// </summary>
        internal static string DescribeTemplatePatchStaleness(TemplatePatchPlan plan)
        {
            if (plan?.StatFingerprint == null) return null;
            if (plan.HashVersion > 0 && plan.HashVersion != EmberContentHash.CurrentVersion)
                return "hashVersion " + plan.HashVersion + " → " + EmberContentHash.CurrentVersion;
            var current = CapturePatchStatFingerprint(plan.ProjectRoot);
            string first = DescribeFirstStatChange(plan.StatFingerprint, current);
            if (first != null) return first;
            try
            {
                var data = ReadPatchDeploymentData(plan.ProjectRoot);
                if (plan.RecordJson != JsonUtility.ToJson(data))
                    return DeployedRecordsPath + "（部署记录内容已变化）";
            }
            catch (Exception error)
            {
                return DeployedRecordsPath + "（" + error.Message + "）";
            }
            return null;
        }

        /// <summary>
        /// 受管五根 + 部署记录 + 基线副本的 stat 级指纹（相对路径 → 长度:最后写入时间）。
        /// baseline.json / .gitattributes 是可重建缓存，故意不进指纹，避免清单自愈后把自己判成过期。
        /// </summary>
        internal static SortedDictionary<string, string> CapturePatchStatFingerprint(string projectRoot)
        {
            var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
            void AddFile(string fullPath)
            {
                string relative = RelativePath(projectRoot, fullPath);
                var info = new FileInfo(fullPath);
                map[relative] = info.Exists
                    ? info.Length.ToString(CultureInfo.InvariantCulture) + ":"
                      + info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)
                    : "<missing>";
            }

            void AddTree(string root)
            {
                var directory = new DirectoryInfo(root);
                if (!directory.Exists)
                {
                    map[RelativePath(projectRoot, root)] = "<missing-dir>";
                    return;
                }
                foreach (var entry in directory.EnumerateDirectories("*", SearchOption.AllDirectories))
                    map[RelativePath(projectRoot, entry.FullName)] = "dir";
                foreach (var entry in directory.EnumerateFiles("*", SearchOption.AllDirectories))
                    AddFile(entry.FullName);
            }

            foreach (string relative in TemplateDirNames)
            {
                string root = Path.Combine(projectRoot, "Assets", relative);
                AddTree(root);
                AddFile(root + ".meta");
            }
            AddFile(Path.Combine(projectRoot, "Assets", "Ember.meta"));
            AddFile(Path.Combine(projectRoot, DeployedRecordsPath));
            AddFile(Path.Combine(projectRoot, DeployedRecordsPath) + ".meta");
            string baselineRoot = Path.Combine(projectRoot, DeploymentBaselinePath);
            AddTree(Path.Combine(baselineRoot, "Assets"));
            AddFile(Path.Combine(baselineRoot, "template.json"));
            return map;
        }

        private static string DescribeFirstStatChange(
            SortedDictionary<string, string> expected,
            SortedDictionary<string, string> current)
        {
            foreach (var pair in expected)
            {
                if (!current.TryGetValue(pair.Key, out string actual))
                    return pair.Key + "（已删除）";
                if (string.Equals(pair.Value, actual, StringComparison.Ordinal)) continue;
                return pair.Key + "（" + DescribeStatDelta(pair.Value, actual) + "）";
            }
            foreach (var pair in current)
                if (!expected.ContainsKey(pair.Key))
                    return pair.Key + "（新增）";
            return null;
        }

        private static string DescribeStatDelta(string expected, string actual)
        {
            if (actual == "<missing>") return "已删除";
            string[] oldParts = expected.Split(':');
            string[] newParts = actual.Split(':');
            if (oldParts.Length == 2 && newParts.Length == 2)
                return string.Equals(oldParts[0], newParts[0], StringComparison.Ordinal)
                    ? "最后写入时间变化"
                    : "大小 " + oldParts[0] + " → " + newParts[0];
            return "状态变化";
        }

        private static string CombinePatchStaleToken(
            SortedDictionary<string, string> fingerprint,
            string baselineHash,
            string recordJson,
            string sourceHash)
        {
            var text = new System.Text.StringBuilder();
            if (fingerprint != null)
                foreach (var pair in fingerprint)
                    text.Append(pair.Key).Append('=').Append(pair.Value).Append('\n');
            text.Append("baseline:").Append(baselineHash).Append('\n');
            text.Append("record:")
                .Append(Ember.Basic.CryptographyUtils.GetMD5(recordJson ?? string.Empty)).Append('\n');
            text.Append("source:").Append(sourceHash).Append('\n');
            text.Append("framework:").Append(GetFrameworkVersion()).Append('\n');
            text.Append("hashVersion:").Append(EmberContentHash.CurrentVersion);
            return Ember.Basic.CryptographyUtils.GetMD5(text.ToString());
        }

        private static void VerifyPatchRaw(EmberTemplateRawTree expected, string path, string label)
        {
            if (expected == null) return;
            var current = EmberTemplateRawTree.Capture(path);
            if (expected.Nodes.SequenceEqual(current.Nodes)) return;
            throw PatchStaleError(label + " · " + DescribeFirstNodeChange(expected.Nodes, current.Nodes));
        }

        private static string DescribeFirstNodeChange(
            SortedDictionary<string, string> expected,
            SortedDictionary<string, string> current)
        {
            foreach (var pair in expected)
            {
                if (!current.TryGetValue(pair.Key, out string actual)) return "删除 " + pair.Key;
                if (!string.Equals(pair.Value, actual, StringComparison.Ordinal)) return "内容变化 " + pair.Key;
            }
            foreach (var pair in current)
                if (!expected.ContainsKey(pair.Key)) return "新增 " + pair.Key;
            return "路径集合变化";
        }

        /// <summary>
        /// 按 template.json 声明或约定判定 generatedFiles / seededFiles：命中即改为自动保留本地，
        /// 不提示、不阻断；路径类型冲突与真实内容冲突仍按原语义处理。
        /// </summary>
        private static List<TemplateChange> ApplyTemplateFileOwnership(
            List<TemplateChange> changes, TemplateInfo template)
        {
            if (changes == null || changes.Count == 0) return changes;
            var result = new List<TemplateChange>(changes.Count);
            foreach (var change in changes)
            {
                var ownership = EmberTemplateOwnership.Classify(template, change.UnitPath);
                if (ownership == TemplateFileOwnership.None
                    || change.UnitKind == TemplateChangeUnitKind.PathTypeConflict
                    || change.Kind == TemplateChangeKind.IdentityDrift
                    || !HasChildSide(change))
                {
                    result.Add(change);
                    continue;
                }

                var kind = ownership == TemplateFileOwnership.Generated
                    ? TemplateChangeKind.KeepChildGenerated
                    : TemplateChangeKind.KeepChildSeeded;
                if (change.Kind == kind)
                {
                    result.Add(change);
                    continue;
                }
                result.Add(new TemplateChange(
                    change.UnitPath,
                    change.UnitKind,
                    kind,
                    TemplateConflictChoice.KeepChild,
                    new List<TemplateFileChange>(change.Files)));
            }
            return result;
        }

        private static bool HasChildSide(TemplateChange change)
        {
            foreach (var file in change.Files)
                if (file.ChildExists) return true;
            return false;
        }

        internal static void CopyPatchFile(string source,string target,string relative,TemplateInfo template)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(source,relative),target,true);
            if (!IsSkillSourcePath(relative, EmberAISkillInstaller.TemplateSourceDirectory))
                RewriteVersionMarkerStrict(target, template.version, template.frameworkVersion);
        }

        private static void ApplyPatchChanges(TemplatePatchPlan plan, string stagedAssets,
            IDictionary<string, TemplateConflictChoice> resolutions, TemplateInfo template)
        {
            plan.ProtectedScenes?.RequireChoices(resolutions);
            foreach (var change in plan.Changes)
            {
                var choice = change.RecommendedChoice;
                if (change.IsConflict && (resolutions == null || !resolutions.TryGetValue(change.UnitPath, out choice)))
                    choice = TemplateConflictChoice.Unresolved;
                if (choice != TemplateConflictChoice.AcceptParent && choice != TemplateConflictChoice.KeepChild)
                    throw new InvalidOperationException("仍有未解决的增量冲突：" + change.UnitPath);
                if (choice == TemplateConflictChoice.KeepChild) continue;
                // 目录/文件类型变化不属于补丁兼容契约；作者应升级 minor。
                if (change.UnitKind == TemplateChangeUnitKind.PathTypeConflict)
                    throw new InvalidOperationException("补丁不能改变路径类型：" + change.UnitPath);
                foreach (var file in change.Files)
                {
                    string target = Path.Combine(stagedAssets, file.RelativePath);
                    if (!file.ParentExists)
                    {
                        if (File.Exists(target)) File.Delete(target);
                        continue;
                    }
                    CopyPatchFile(plan.SourceAssets,target,file.RelativePath,template);
                }
                if (change.UnitKind == TemplateChangeUnitKind.DirectoryMetadata
                    && Directory.Exists(Path.Combine(plan.SourceAssets, change.UnitPath)))
                    Directory.CreateDirectory(Path.Combine(stagedAssets, change.UnitPath));
            }
            plan.ProtectedScenes?.Verify(stagedAssets);
            plan.Migration?.Stage(stagedAssets,plan.SourceAssets);
            if (plan.Migration == null && EmberSceneMigration.Live(plan.ProjectRoot) && EmberSceneModeService.Declared)
            {
                var resolved = EmberSceneModeService.Resolve();
                resolved.Check();
                EmberSceneMigration.PreserveLegacy(stagedAssets,plan.SourceAssets,GetActiveDeployedTemplate());
                var path = AssetDatabase.GetAssetPath(resolved.Proof.Config);
                foreach (var suffix in new[]{"",".meta"})
                    File.Copy(path+suffix,Path.Combine(stagedAssets,path.Substring(7)+suffix),true);
            }
            plan.ProtectedScenes?.Verify(stagedAssets);
            // 仅删除已无 .meta 且为空的目录，避免 Unity 重新为已删除目录生成 GUID。
            foreach (string directory in Directory.GetDirectories(stagedAssets, "*", SearchOption.AllDirectories)
                         .OrderByDescending(p => p.Length))
                if (!File.Exists(directory + ".meta") && !Directory.EnumerateFileSystemEntries(directory).Any())
                    Directory.Delete(directory);
            foreach (var change in plan.Changes.Where(c => c.UnitKind == TemplateChangeUnitKind.DirectoryMetadata))
            {
                string directory = Path.Combine(stagedAssets, change.UnitPath);
                if (Directory.Exists(directory) && !File.Exists(directory + ".meta"))
                    throw new InvalidDataException("仍保留目录内容时不能移除其 .meta，请保留本地目录元数据：" + change.UnitPath);
            }
        }

        private static void EnsurePatchEditorReady()
        {
            if (IsEmbeddedPackage())
                throw new InvalidOperationException("框架开发项目请使用模板加载/保存流程；增量更新用于消费项目。");
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请在编辑器空闲且退出播放模式后更新模板。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException("已取消模板更新。");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("仍有未保存场景；请保存或关闭后再预览/应用补丁。");
            AssetDatabase.SaveAssets();
        }
        #endregion

        // --------------------------------------------------------

        #region 外部方法
        internal static bool StrictVersion(string value) =>
            !string.IsNullOrEmpty(value) && value.Split('.').Length == 3 &&
            value.Split('.').All(p => p.Length > 0 && p.All(c => c >= '0' && c <= '9') && int.TryParse(p, out _));

        /// <summary>严格三段版本，只接受同 major.minor 内向前升级；允许跨越多个 patch。</summary>
        public static bool IsForwardTemplatePatch(string from, string to)
        {
            return StrictVersion(from) && StrictVersion(to) && Version.TryParse(from, out var oldVersion) && Version.TryParse(to, out var newVersion)
                && oldVersion.Build >= 0 && newVersion.Build >= 0 && oldVersion.Revision == -1 && newVersion.Revision == -1
                && oldVersion.Major == newVersion.Major && oldVersion.Minor == newVersion.Minor
                && newVersion.Build > oldVersion.Build;
        }

        /// <summary>预览同模板补丁升级；只建立临时比较副本，不修改业务文件。</summary>
        public static TemplatePatchPlan PreviewTemplatePatch(string templateId)
        {
            ConsumerPlanService.CheckEditor();
            var template = GetCompatibleTemplates().Find(t => t.id == templateId)
                ?? throw new InvalidOperationException("模板不存在或与当前框架不兼容。");
            return BuildTemplatePatchPlan(Directory.GetParent(Application.dataPath).FullName,
                Path.Combine(GetResolvedPath(PACKAGE), "Templates~", templateId, "Assets"), template);
        }

        internal static TemplatePatchPlan BuildTemplatePatchPlan(string projectRoot, string sourceAssets, TemplateInfo template,
            Action<string> previewStaged = null, Action<string> beforeNormalizeForTest = null, Action<string, string> copiedForTest = null)
        {
            var data = ReadPatchDeploymentData(projectRoot);
            var active = ResolveActiveDeployment(data);
            ValidatePatchVersion(active, template);
            EnsureStoredContentMatchesMetadata(template, sourceAssets, "增量预览");
            string baseline = ValidateDeploymentBaseline(projectRoot, active);
            var plan = new TemplatePatchPlan
            {
                Migration = EmberSceneMigration.Preview(projectRoot,sourceAssets,template,true),
                TemplateId = template.id, FromVersion = active.version, ToVersion = template.version,
                ProjectRoot = projectRoot, SourceAssets = sourceAssets, SourceHash = template.contentHash,
                BaselineHash = ComputeTemplateContentHash(baseline), ProjectHash = PatchProjectHash(projectRoot),
                RecordJson = JsonUtility.ToJson(data), TemplateJson = JsonUtility.ToJson(template),
                SourceRaw = EmberTemplateRawTree.Capture(sourceAssets),
                BaselineRaw = EmberTemplateRawTree.Capture(Path.Combine(projectRoot, DeploymentBaselinePath)),
                RecordRaw = EmberTemplateRawTree.Capture(Path.Combine(projectRoot, DeployedRecordsPath)),
                ProjectRaw = TemplateDirNames.Select(p => EmberTemplateRawTree.Capture(Path.Combine(projectRoot, "Assets", p))).ToArray()
            };
            if (EmberSceneMigration.Live(projectRoot) && (plan.Migration?.Upgrade==true || active.sceneUpgrade))
            {
                var roles=plan.Migration ?? JsonUtility.FromJson<EmberSceneMigration>(
                    File.ReadAllText(Path.Combine(sourceAssets,EmberSceneMigration.Manifest)));
                if (plan.Migration==null)
                {
                    roles.VerifyLegacyRoles(projectRoot,sourceAssets,active);
                    roles.RetainLevels(active,Path.Combine(projectRoot,"Assets"),sourceAssets);
                }
                plan.ProtectedScenes=LegacySceneProtection.Capture(roles,Path.Combine(projectRoot,"Assets"));
                if (!string.IsNullOrEmpty(template.parentId))
                    plan.ParentSnapshotRaw=EmberTemplateRawTree.Capture(plan.ParentSnapshot);
            }
            // 正式项目必须绑定来源原件。仅离线、无模板元数据的纯目录夹具沿用原输入。
            if (EmberSceneMigration.Live(projectRoot) || File.Exists(plan.SourceMetadataPath))
                BindPatchSourceMetadata(plan);
            plan.SidecarPaths = PatchOutsidePaths(projectRoot);
            plan.SidecarRaw = plan.SidecarPaths.Select(EmberTemplateRawTree.Capture).ToArray();
            // 失效指纹与算法版本在预览时绑定；应用前必须重新核对（提交期 guard 才是权威）。
            plan.HashVersion = EmberContentHash.CurrentVersion;
            plan.StatFingerprint = CapturePatchStatFingerprint(projectRoot);
            plan.StaleToken = CombinePatchStaleToken(
                plan.StatFingerprint, plan.BaselineHash, plan.RecordJson, plan.SourceHash);
            var result = EmberTemplateTemporaryDirectory.Run(projectRoot, "EmberPatchPreview", stage =>
            {
                string old = Path.Combine(stage, "Old"), incoming = Path.Combine(stage, "Incoming"), local = Path.Combine(stage, "Local");
                CopyPatchAssets(baseline, old, true, beforeNormalizeForTest, copiedForTest);
                CopyPatchAssets(sourceAssets, incoming, true, beforeNormalizeForTest, copiedForTest);
                CopyPatchAssets(Path.Combine(projectRoot, "Assets"), local, true, beforeNormalizeForTest, copiedForTest);
                previewStaged?.Invoke(stage);
                EmberTemplateInheritanceEngine.ValidateCaseInsensitivePathUniqueness(
                    new[] { old, incoming, local }.SelectMany(root =>
                        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(file => RelativePath(root, file)))
                        .Distinct(StringComparer.Ordinal));
                var changes = ApplyTemplateFileOwnership(
                        EmberTemplateInheritanceEngine.BuildThreeWayChanges(old, incoming, local), template);
                plan.ProtectedScenes?.Lock(changes,old,incoming,local);
                plan.Changes=changes.AsReadOnly();
                ValidatePatchPlan(plan, template);
                return plan;
            });
            return result;
        }

        /// <summary>应用已审阅补丁；AcceptParent=采用新版，KeepChild=保留本地。所有冲突必须明确解决。</summary>
        public static int ApplyTemplatePatch(TemplatePatchPlan plan, IDictionary<string, TemplateConflictChoice> resolutions)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            ConsumerPlanService.CheckEditor();
            var template = GetCompatibleTemplates().Find(t => t.id == plan.TemplateId)
                ?? throw new InvalidOperationException("模板不存在或与当前框架不兼容。");
            string root = Directory.GetParent(Application.dataPath).FullName;
            string source = Path.Combine(GetResolvedPath(PACKAGE), "Templates~", template.id, "Assets");
            if (Path.GetFullPath(root) != Path.GetFullPath(plan.ProjectRoot)
                || Path.GetFullPath(source) != Path.GetFullPath(plan.SourceAssets))
                throw new InvalidOperationException("补丁预览不属于当前项目或包。");
            plan.ProtectedScenes?.RequireChoices(resolutions);
            plan.Migration?.Confirm(message=>EditorUtility.DisplayDialog("确认场景迁移",message,"确认","取消"));
            int count = CommitTemplatePatch(plan, template, resolutions, true);
            AssetDatabase.Refresh();
            RegisterBuildSettings(true);
            EmberSceneMappingCreator.EnsureAndRescan();
            return count;
        }

        internal static int CommitTemplatePatch(TemplatePatchPlan plan, TemplateInfo template,
            IDictionary<string, TemplateConflictChoice> resolutions, bool confirmSkills = false, Action<int> faultInjector = null,
            EmberTemplateTemporaryDirectory.TestHooks scopeHooksForTest = null,
            Action<EmberTemplateCommitOptions> configureCommitForTest = null, bool defaultCommitForTest = false)
        {
            ValidatePatchPlan(plan, template);
            plan.ProtectedScenes?.RequireChoices(resolutions);
            EmberTemplateCommitOptions commitOptions = null;
            AssetDatabase.DisallowAutoRefresh();
            var startedAt = DateTime.UtcNow;
            try
            {
                int written = EmberTemplateTemporaryDirectory.Run(plan.ProjectRoot, "EmberPatchApply", stage =>
                {
                    string assets = Path.Combine(stage, "Assets");
                    CopyPatchAssets(Path.Combine(plan.ProjectRoot, "Assets"), assets, false);
                    ApplyPatchChanges(plan, assets, resolutions, template);
                    ConsumerPlanService.VerifyStaging?.Invoke(assets);
                    if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(assets, out _, out string error))
                        throw new InvalidDataException("增量结果资源校验失败：" + error);
                    EnsureNoTemplateGuidCollisions(plan.ProjectRoot, assets, true);
                    var skills = confirmSkills ? ConfirmLifecycleSkills(plan.ProjectRoot, assets, template, false)
                        : PreviewSkills(plan.ProjectRoot, assets, template, template.id);
                    EmberAISkillInstaller.ValidateTemplatePreview(skills);
                    var targets = new List<TemplateTransactionTarget>();
                    int count = 0;
                    // 逐文件提交，仅写发生变化的文件；本地独有内容与顶层目录 GUID 保持原位。
                    foreach (string relative in TemplateDirNames)
                    {
                        string destination = Path.Combine(plan.ProjectRoot, "Assets", relative);
                        string prepared = Path.Combine(assets, relative);
                        var files = new HashSet<string>(StringComparer.Ordinal);
                        if (Directory.Exists(destination))
                            foreach (string file in Directory.GetFiles(destination, "*", SearchOption.AllDirectories))
                                files.Add(relative + "/" + RelativePath(destination, file));
                        if (Directory.Exists(prepared))
                            foreach (string file in Directory.GetFiles(prepared, "*", SearchOption.AllDirectories))
                                files.Add(relative + "/" + RelativePath(prepared, file));
                        // 新增/删除目录作为事务单元，保证空目录及其 GUID 不会在导入后被重新生成。
                        var directoryTargets = new List<string>();
                        var candidates = new List<string>();
                        if (!Directory.Exists(destination) && Directory.Exists(prepared)) candidates.Add(relative);
                        if (Directory.Exists(destination))
                            candidates.AddRange(Directory.GetDirectories(destination, "*", SearchOption.AllDirectories)
                                .Select(p => relative + "/" + RelativePath(destination, p))
                                .Where(p => !Directory.Exists(Path.Combine(assets, p))));
                        if (Directory.Exists(prepared))
                            candidates.AddRange(Directory.GetDirectories(prepared, "*", SearchOption.AllDirectories)
                                .Select(p => relative + "/" + RelativePath(prepared, p))
                                .Where(p => !Directory.Exists(Path.Combine(plan.ProjectRoot, "Assets", p))));
                        foreach (string directory in candidates.OrderBy(p => p.Length))
                        {
                            if (directoryTargets.Any(p => directory.StartsWith(p + "/", StringComparison.Ordinal))) continue;
                            directoryTargets.Add(directory);
                            string stagedDirectory = Path.Combine(assets, directory);
                            targets.Add(new TemplateTransactionTarget(stagedDirectory,
                                Path.Combine(plan.ProjectRoot, "Assets", directory), !Directory.Exists(stagedDirectory)));
                        }
                        foreach (string file in files.OrderBy(p => p, StringComparer.Ordinal))
                        {
                            string stagedFile = Path.Combine(assets, file), liveFile = Path.Combine(plan.ProjectRoot, "Assets", file);
                            if (File.Exists(stagedFile) && File.Exists(liveFile)
                                && File.ReadAllBytes(stagedFile).SequenceEqual(File.ReadAllBytes(liveFile))) continue;
                            if (!directoryTargets.Any(p => file.StartsWith(p + "/", StringComparison.Ordinal)))
                                targets.Add(new TemplateTransactionTarget(stagedFile, liveFile, !File.Exists(stagedFile)));
                            count++;
                        }
                    }
                    AddDeploymentBaseline(targets, stage, plan.ProjectRoot, plan.SourceAssets, template);
                    int dataTargetCount = targets.Count;
                    commitOptions = defaultCommitForTest ? null : EmberTemplateCommitOptions.ForWindows(stage, dataTargetCount);
                    if (plan.Migration != null || plan.ProtectedScenes!=null) commitOptions ??= new EmberTemplateCommitOptions(stage,dataTargetCount);
                    AddDeploymentRecord(targets, stage, plan.ProjectRoot, template, plan.Migration);
                    AddPreparedSkills(targets, skills, true, commitOptions?.StageRoot);
                    Action verifyRenderingLayers = PrepareRenderingLayers(targets, stage, plan.ProjectRoot, assets);
                    plan.ProtectedScenes?.GuardTargets(Path.Combine(plan.ProjectRoot,"Assets"),targets.Select(t=>t.DestinationPath));
                    ValidatePatchPlan(plan, template);
                    EmberAISkillInstaller.ValidateTemplatePreview(skills);
                    EnsureNoTemplateGuidCollisions(plan.ProjectRoot, assets, true);
                    if (commitOptions != null)
                    {
                        ConfigurePatchProjection(commitOptions, targets, plan, template, skills);
                        configureCommitForTest?.Invoke(commitOptions);
                    }
                    verifyRenderingLayers();
                    EmberTemplateTransaction.CommitPreparedTargets(targets, faultInjector, commitOptions, () =>
                    {
                        VerifyPatchSourceMetadata(plan);
                        if (plan.Migration == null && plan.ProtectedScenes==null) return;
                        plan.ProtectedScenes?.RequireChoices(resolutions);
                        plan.ProtectedScenes?.Verify(assets);
                        ValidatePatchPlan(plan, template);
                        plan.Migration?.Verify();
                    });
                    return count;
                }, committedOnSuccess: true, hooks: scopeHooksForTest, retainStage: () => commitOptions?.RetainStage == true);
                EmberTemplateUpgradeReceipts.TryWriteApply(plan, template, resolutions, written,
                    DateTime.UtcNow - startedAt, null);
                return written;
            }
            catch (Exception error)
            {
                EmberTemplateUpgradeReceipts.TryWriteApply(plan, template, resolutions, 0,
                    DateTime.UtcNow - startedAt, error);
                throw;
            }
            finally
            {
                AssetDatabase.AllowAutoRefresh();
            }
        }

        /// <summary>可复制给本地恢复 Skill 的冲突交接日志；不包含文件正文，不是覆盖授权。</summary>
        public static string BuildTemplatePatchConflictLog(TemplatePatchPlan plan,
            IDictionary<string, TemplateConflictChoice> resolutions = null)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var lines = new List<string>
            {
                "Ember 模板增量冲突日志 v1",
                "生成时间 UTC: " + DateTime.UtcNow.ToString("o"),
                "项目: " + Path.GetFullPath(plan.ProjectRoot),
                "模板: " + plan.TemplateId,
                "版本: " + plan.FromVersion + " -> " + plan.ToVersion,
                "旧模板原稿: " + Path.Combine(plan.ProjectRoot, DeploymentBaselinePath, "Assets"),
                "新版模板: " + Path.GetFullPath(plan.SourceAssets),
                "本地内容: " + Path.Combine(plan.ProjectRoot, "Assets"),
                "部署记录: " + Path.Combine(plan.ProjectRoot, DeployedRecordsPath),
                "旧基线树 hash: " + plan.BaselineHash,
                "新版树 hash: " + plan.SourceHash,
                "本地受管目录指纹:",
                plan.ProjectHash,
                "",
                "日志是诊断快照，不代表冲突已解决或授权覆盖。先核对项目身份、版本及指纹。",
                "单文件 hash 使用模板算法（文本 CRLF 归一化；生成版本头统一为 0.0.0）；原稿路径下保留真实版本头。",
                "Skill 只修改项目本地文件；不得修改包内模板或旧基线，不得自行推进部署版本。",
                "合并完成后回到项目中心重新预览；同文件仍会显示双方修改，核对合并结果后选择保留本地，再应用。",
                ""
            };
            foreach (var change in plan.Changes.Where(c => c.IsConflict))
            {
                var choice = TemplateConflictChoice.Unresolved;
                if (resolutions != null && resolutions.TryGetValue(change.UnitPath, out var selected)) choice = selected;
                lines.Add("冲突: " + change.UnitPath);
                lines.Add("类型: " + change.Kind + " / " + change.UnitKind);
                lines.Add("理由码: " + EmberTemplateOwnership.ReasonCode(change.Kind));
                lines.Add("当前选择: " + choice + "（尚未提交）");
                foreach (var file in change.Files)
                {
                    lines.Add("  文件: " + file.RelativePath);
                    lines.Add("  旧版: " + (file.OldHash ?? "<不存在>") + " | GUID: " + (file.OldGuid ?? "-"));
                    lines.Add("  新版: " + (file.ParentHash ?? "<不存在>") + " | GUID: " + (file.ParentGuid ?? "-"));
                    lines.Add("  本地: " + (file.ChildHash ?? "<不存在>") + " | GUID: " + (file.ChildGuid ?? "-"));
                }
                lines.Add("");
            }
            if (!plan.Changes.Any(c => c.IsConflict)) lines.Add("没有文件级冲突。");
            return string.Join("\n", lines);
        }

        /// <summary>旧记录恢复基线：仅接受与部署 hash 完全匹配的旧模板原稿，项目 Assets 不变。</summary>
        public static void RestoreTemplateDeploymentBaseline(string oldTemplateAssets)
        {
            EnsurePatchEditorReady();
            RestoreTemplateDeploymentBaseline(Directory.GetParent(Application.dataPath).FullName, oldTemplateAssets);
        }

        internal static void RestoreTemplateDeploymentBaseline(string projectRoot, string oldTemplateAssets)
        {
            var data = ReadPatchDeploymentData(projectRoot);
            var active = ResolveActiveDeployment(data);
            string hash = ComputeTemplateContentHash(oldTemplateAssets);
            if (string.IsNullOrEmpty(active.contentHash) || hash != active.contentHash)
                throw new InvalidDataException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                    $"所选旧模板与部署记录 hash 不匹配，不能作为升级基线：记录 {active.contentHash}，所选 {hash}。"
                    + "请选择与部署版本完全一致的旧原稿目录。"));
            var template = new TemplateInfo { schemaVersion = EmberTemplateInheritanceEngine.CurrentSchemaVersion,
                id = active.templateId, version = active.version,
                frameworkVersion = active.frameworkVersion, contentHash = hash, versionedContentHash = hash };
            string stage = Path.Combine(projectRoot, "Temp", "EmberBaseline-" + Guid.NewGuid().ToString("N") + "~");
            try
            {
                var targets = new List<TemplateTransactionTarget>();
                AddDeploymentBaseline(targets, stage, projectRoot, oldTemplateAssets, template);
                if (JsonUtility.ToJson(data) != JsonUtility.ToJson(ReadPatchDeploymentData(projectRoot)))
                    throw new IOException("部署记录已变化，请重试。");
                EmberTemplateTransaction.CommitPreparedTargets(targets);
            }
            finally { TryCleanTransactionPath(stage); }
        }
        #endregion
    }
}
