// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Gate = Ember.UPMManager.Editor.EmberProjectOperationGate;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        /// <summary>消费端单次审阅。临时目录不跨帧，最终投影只返回字节副本。</summary>
        internal static partial class ConsumerPlanService
        {
            [ThreadStatic] internal static Action<string> VerifyStaging;

            internal enum Mode { First, Repair, Switch, Replace, Reinstall, Patch }

            internal static bool ConfirmReplacement(string title, string details, Func<string,string,string,string,bool> dialog)
                => dialog(title, "全量部署将覆盖模板管理范围内的本地内容，包括场景、代码和配置。请自行备份，部署后自行恢复所需修改。"
                    + details, "确认全量部署", "取消");

            internal sealed class Projection
            {
                private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
                internal IReadOnlyList<string> Paths { get; }
                internal string Digest { get; }
                internal byte[] Read(string path) => (byte[])_files[path].Clone();

                internal bool Preserves(string relativePath) =>
                    _files.TryGetValue(relativePath, out var bytes)
                    && bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(Application.dataPath, relativePath)));

                internal Projection(string assets, SortedDictionary<string, string> nodes)
                {
                    foreach (var entry in nodes.Where(x => x.Value.StartsWith("F:")))
                        _files.Add(entry.Key, EmberTemplateFileSystem.File.ReadAllBytes(Path.Combine(assets, entry.Key)));
                    Paths = Array.AsReadOnly(_files.Keys.ToArray());
                    Digest = Hash(nodes);
                }
            }

            internal sealed class Plan
            {
                internal string Root, Source, Input, Scene, Title, Skills, Token, Layers;
                internal readonly string Id = Guid.NewGuid().ToString("N");
                internal bool Live => Scene != null;
                internal bool Closed;
                internal string StaleReason;
                internal SortedDictionary<string, string> Snapshot;
                internal Mode Action;
                internal TemplateInfo Target;
                internal TemplatePatchPlan Patch;
                internal EmberReplacementScenes ReplacementScenes;
                internal string SceneReview;
                internal Dictionary<string, TemplateConflictChoice> Choices;
                internal Projection Candidate;
                internal string[] Impact;
                internal bool Replace => Action == Mode.Switch || Action == Mode.Replace || Action == Mode.Reinstall;
                internal void Cancel() { Closed = true; Candidate = null; Choices?.Clear(); }
                internal void Expire(string reason)
                {
                    StaleReason ??= reason;
                    Cancel();
                }
                internal Projection Final()
                {
                    Verify(this);
                    return Candidate ?? throw new InvalidOperationException("仍有未解决冲突。");
                }
            }

            internal static Mode Classify(DeployedTemplateRecord old, TemplateInfo target, bool replace)
            {
                if (!StrictVersion(target.version) || string.IsNullOrWhiteSpace(target.contentHash))
                    throw new InvalidOperationException("目标版本非法或缺少 hash。");
                if (old == null && !replace) return Mode.First;
                if (old == null || !StrictVersion(old.version) || string.IsNullOrWhiteSpace(old.contentHash))
                    throw new InvalidOperationException("部署身份、版本或历史 hash 无效。");
                if (replace && target.contentHash != target.versionedContentHash)
                    throw new InvalidOperationException("全量部署需要已封存目标。");
                if (old.templateId != target.id)
                    return replace ? Mode.Switch : throw new InvalidOperationException("更换模板须明确选择完整替换。");
                bool same = old.version == target.version && old.contentHash == target.contentHash;
                if (replace) return same ? Mode.Reinstall : Mode.Replace;
                if (IsForwardTemplatePatch(old.version, target.version))
                {
                    ValidatePatchVersion(old, target);
                    return Mode.Patch;
                }
                if (!same) throw new InvalidOperationException("同版异 hash、倒退或跨版本不能补齐或增量升级。");
                return Mode.Repair;
            }

            // 动态字形纹理由导入器生成，保存项目也可能保持 dirty。允许的阶段由调用方判定。
            internal static bool IsTransientFontAtlas(UnityEngine.Object asset)
            {
                if (!(asset is Texture2D texture) || !AssetDatabase.IsSubAsset(texture)
                    || texture.isReadable || texture.format != TextureFormat.Alpha8) return false;
                string path = AssetDatabase.GetAssetPath(texture);
                if (!path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(path) || !File.Exists(path + ".meta")) return false;
                return AssetImporter.GetAtPath(path) is TrueTypeFontImporter importer && !EditorUtility.IsDirty(importer)
                    && AssetDatabase.LoadMainAssetAtPath(path) is Font font && !EditorUtility.IsDirty(font)
                    && font.dynamic && font.material && font.material.mainTexture == texture;
            }

            internal enum AssetPhase { Preview, Write, Resume, AfterRefresh }

            // 清单修复和基线恢复只写部署记录，不改 Assets。
            internal static void CheckEditor() => CheckEditor(AssetPhase.Preview);

            private static void CheckEditor(AssetPhase phase, Projection candidate = null)
            {
                Gate.EnsureAvailable();
                if (IsEmbeddedPackage() || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                    EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                    throw new InvalidOperationException("仅限消费工程空闲编辑态，请退出 Prefab Stage。");
                for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                {
                    var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                    if (scene.isDirty) throw new InvalidOperationException("请先保存场景：" + scene.path);
                }
                CheckAssetChanges(phase, candidate);
            }

            internal static void CheckAssetChanges(AssetPhase phase, Projection candidate = null)
            {
                // Inspector 的 Apply 草稿可能还未写入导入器，不能只查主资源的 Dirty。
                foreach (var editor in Resources.FindObjectsOfTypeAll<UnityEditor.AssetImporters.AssetImporterEditor>())
                {
                    if (!editor || !editor.target || !editor.HasModified()) continue;
                    foreach (var target in editor.targets)
                        if (target is AssetImporter importer && importer.assetPath.StartsWith("Assets/", StringComparison.Ordinal))
                            throw ImportSettingsError(importer);
                }
                foreach (var asset in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
                    CheckAssetChange(asset, phase, candidate);
            }

            private static InvalidOperationException ImportSettingsError(AssetImporter importer) =>
                new InvalidOperationException($"导入设置有待确认的修改：{importer.assetPath}（{importer.GetType().Name}）。请在 Inspector 核对并应用需要保留的设置，等待导入结束后重试。");

            internal static void CheckAssetChange(UnityEngine.Object asset, AssetPhase phase, Projection candidate = null)
            {
                if (!asset || !EditorUtility.IsPersistent(asset) || !EditorUtility.IsDirty(asset)) return;
                if (asset is AssetImporter pending)
                {
                    if (pending.assetPath.StartsWith("Assets/", StringComparison.Ordinal)) throw ImportSettingsError(pending);
                    return;
                }
                string path = AssetDatabase.GetAssetPath(asset);
                if (!path.StartsWith("Assets/", StringComparison.Ordinal)) return;
                if (IsTransientFontAtlas(asset))
                {
                    if (phase == AssetPhase.Preview || phase == AssetPhase.AfterRefresh) return;
                    throw new InvalidOperationException($"动态字体图集仍为 Dirty：{path}。当前写入或续办阶段不能确认图集可安全保留，请核对字体和导入设置，保留现场并反馈操作阶段。");
                }

                // 预览和已提交的续办不覆盖 Shader。写入时受管文件与 meta 必须在最终候选中原样保留。
                var importer = AssetImporter.GetAtPath(path);
                if (importer && EditorUtility.IsDirty(importer)) throw ImportSettingsError(importer);
                string relative = path.Substring("Assets/".Length);
                bool managed = IsManagedTemplatePath(relative);
                if (asset is Shader && importer is ShaderImporter && asset.hideFlags == HideFlags.NotEditable
                    && AssetDatabase.IsMainAsset(asset) && AssetDatabase.IsForeignAsset(asset)
                    && path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(path) && File.Exists(path + ".meta")
                    && AssetDatabase.LoadMainAssetAtPath(path) == asset)
                {
                    if (!managed || phase == AssetPhase.Preview || phase == AssetPhase.Resume || phase == AssetPhase.AfterRefresh ||
                        (candidate != null && candidate.Preserves(relative) && candidate.Preserves(relative + ".meta"))) return;
                    throw new InvalidOperationException($"受管 Shader 仍为 Dirty：{path}。写入前无法证明候选完整保留源文件和 .meta，请核对预览差异与导入设置后重新预览。");
                }

                throw new InvalidOperationException($"请先处理未保存资源：{path}（{asset.GetType().Name}，{asset.name}，"
                    + $"Dirty 计数 {EditorUtility.GetDirtyCount(asset)}，导入器 {(importer ? importer.GetType().Name : "未知")}，"
                    + $"{(managed ? "模板受管" : "模板范围外")}）。无法确认仅为临时状态。请核对并保存作者修改，检查 Inspector 导入设置。"
                    + "若保存后仍被拦截，请保留现场并反馈此信息及最近的导入或编辑操作。");
            }

            private static string EditorInput(string id, AssetPhase phase, Projection candidate = null)
            {
                CheckEditor(phase, candidate);
                EmberEditorMetadataCache.ValidateNow();
                var reader = new EmberProjectCenterReader();
                if (reader.Error != null || reader.Ambiguous || !reader.Compatible.Contains(id))
                    throw new InvalidOperationException(reader.Error ?? "模板或当前身份不可用。");
                return EmberSceneModeService.Context() + EmberSceneModeService.Resolve().Signature + reader.Scope + "|" + GetTemplateAssetsPath(id) + "|" +
                    string.Join("|", EditorSceneManager.GetSceneManagerSetup().Select(s => s.path + s.isLoaded + s.isActive)) +
                    UnityEngine.JsonUtility.ToJson(EmberBuildSceneDeclarations.instance) + string.Join("|", EditorBuildSettings.globalScenes.Select(s => s.path + s.enabled));
            }

            private static string Hash(IEnumerable<KeyValuePair<string, string>> nodes)
            {
                using var sha = SHA256.Create();
                var text = string.Concat(nodes.Select(x => x.Key.Length + ":" + x.Key + x.Value.Length + ":" + x.Value));
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
            }

            private static SortedDictionary<string, string> Managed(string assets)
            {
                var items = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach (string root in TemplateDirNames)
                    foreach (var node in EmberTemplateRawTree.Capture(Path.Combine(assets, root)).Nodes)
                        items.Add(node.Key == "" ? root : root + "/" + node.Key, node.Value);
                return items;
            }

            private static SortedDictionary<string, string> Inputs(Plan p)
            {
                var paths = TemplateDirNames.Select(x => Path.Combine(p.Root, "Assets", x))
                    .Concat(PatchOutsidePaths(p.Root)).Concat(new[] { p.Source, Path.Combine(p.Root, DeploymentBaselinePath) })
                    .Concat(new[] { DeployedRecordsPath, EditingRecordPath, TAG_MANAGER, "ProjectSettings/EmberExtensions.json",
                        "ProjectSettings/EmberProjectSkills", ".agents/ember-ai-skills.json", ".agents/skills",
                        "Packages/manifest.json", "Packages/packages-lock.json" }.Select(x => Path.Combine(p.Root, x)));
                if (p.Live)
                {
                    string package = GetResolvedPath(PACKAGE);
                    paths = paths.Append(Path.Combine(package, "package.json")).Concat(
                        Directory.GetDirectories(Path.Combine(package, "Templates~")).Select(x => Path.Combine(x, "template.json")));
                }
                var inputs = new SortedDictionary<string, string>(StringComparer.Ordinal)
                    { ["template"] = JsonUtility.ToJson(p.Target), ["hashVersion"] = EmberContentHash.CurrentVersion.ToString() };
                foreach (string path in paths)
                    foreach (var node in EmberTemplateRawTree.Capture(path).Nodes)
                        inputs[Path.GetFullPath(EmberTemplateRawTree.At(path, node.Key))] = node.Value;
                return inputs;
            }

            internal static string FirstDifference(Plan p)
            {
                var current = Inputs(p);
                return p.Snapshot.SequenceEqual(current) ? null : DescribeFirstNodeChange(p.Snapshot, current);
            }

            internal static void Verify(Plan p, AssetPhase phase = AssetPhase.Preview)
            {
                if (p.Closed) throw new IOException(p.StaleReason ?? "计划已取消或已使用，请重新预览。");
                try
                {
                    string difference = FirstDifference(p);
                    if (difference != null) throw new IOException(difference);
                    if (p.Live && EditorInput(p.Target.id, phase, p.Candidate) != p.Scene)
                        throw new IOException("正式身份、目录代次、场景或 Build Settings 变化。");
                    p.ReplacementScenes?.Verify();
                    if (p.Patch != null) ValidatePatchPlan(p.Patch, p.Target);
                }
                catch (Exception ex)
                {
                    p.Expire("预览已失效，请重新预览。首差：" + ex.Message);
                    throw new IOException(p.StaleReason, ex);
                }
            }

            internal static Plan Preview(string id, bool replace)
            {
                string scene = EditorInput(id, AssetPhase.Preview);
                return Build(Directory.GetParent(Application.dataPath).FullName, GetTemplateAssetsPath(id),
                    GetCompatibleTemplates().Single(t => t.id == id), replace, scene);
            }

            internal static Plan Fixture(string root, string source, TemplateInfo target, bool replace = false)
            {
                string prefix = Path.GetFullPath("Library") + Path.DirectorySeparatorChar + "EmberPatchTests-";
                if (!Path.GetFullPath(root).StartsWith(prefix, StringComparison.Ordinal) ||
                    !Path.GetFullPath(source).StartsWith(prefix, StringComparison.Ordinal)) throw new ArgumentException();
                EmberTemplateTransaction.ValidatePathLinks(root);
                return Build(root, source, target, replace, null);
            }

            private static Plan Build(string root, string source, TemplateInfo target, bool replace, string scene)
            {
                var data = File.Exists(Path.Combine(root, DeployedRecordsPath)) ? ReadPatchDeploymentData(root) : new DeployedTemplatesData();
                string reason = replace ? GetReplacementDeploymentBlockReason(data, target.id) : GetDeploymentBlockReason(data, target.id);
                if (reason != null) throw new InvalidOperationException(reason);
                var old = ResolveActiveDeployment(data);
                var mode = Classify(old, target, replace);
                string label = new[] { "首次部署", "补齐缺失", "更换模板", "完整替换", "完整重新部署", "前向 Patch" }[(int)mode];
                var p = new Plan { Root = root, Source = source, Target = target,
                    Action = mode, Scene = scene, Token = Latest(root)?.id,
                    Title = $"{label}     {old?.templateId ?? "未部署"} {old?.version}   →   {target.id} {target.version}" };
                if (p.Live)
                {
                    var migration = EmberSceneMigration.Preview(root,source,target,mode == Mode.Patch,p.Replace);
                    if (p.Replace)
                    {
                        p.ReplacementScenes = new EmberReplacementScenes(migration != null);
                        p.SceneReview = migration?.Message + p.ReplacementScenes.Message;
                    }
                    else if (migration != null) p.Title += "\n" + migration.Message;
                }
                p.Snapshot = Inputs(p);
                p.Input = Hash(p.Snapshot);
                EnsureStoredContentMatchesMetadata(target, source, "部署预览");
                if (mode == Mode.Patch) p.Patch = BuildTemplatePatchPlan(root, source, target);
                Resolve(p, new Dictionary<string, TemplateConflictChoice>());
                return p;
            }

            internal static void Resolve(Plan p, IDictionary<string, TemplateConflictChoice> choices)
            {
                Verify(p);
                p.Patch?.ProtectedScenes?.RequireChoices(choices);
                p.Candidate = null;
                p.Choices = new Dictionary<string, TemplateConflictChoice>(choices);
                if (p.Patch != null && p.Patch.Changes.Any(c => c.IsConflict &&
                    (!choices.TryGetValue(c.UnitPath, out var v) || v == TemplateConflictChoice.Unresolved))) return;
                if (p.Patch != null && p.Patch.Changes.Any(c => c.IsConflict &&
                    choices[c.UnitPath] != TemplateConflictChoice.AcceptParent && choices[c.UnitPath] != TemplateConflictChoice.KeepChild))
                    throw new InvalidOperationException("冲突选择无效。");
                var projection = EmberTemplateTemporaryDirectory.Run(p.Root, "EmberPatchPreview", stage =>
                {
                    string assets = Path.Combine(stage, "Assets");
                    Directory.CreateDirectory(assets);
                    string local = Path.Combine(p.Root, "Assets");
                    var targets = new List<TemplateTransactionTarget>();
                    if (p.Patch != null)
                    {
                        CopyPatchAssets(local, assets, false);
                        ApplyPatchChanges(p.Patch, assets, p.Choices, p.Target);
                        if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(assets, out _, out string error))
                            throw new InvalidDataException(error);
                    }
                    else
                    {
                        EnsureNoTemplateGuidCollisions(p.Root, p.Source, p.Replace);
                        StageDeployment(p.Root, p.Source, p.Target, p.Replace, false, stage, targets);
                    }
                    EmberTemplateInheritanceEngine.ValidateCaseInsensitivePathUniqueness(Managed(assets).Keys);
                    EnsureNoTemplateGuidCollisions(p.Root, assets, true);
                    int before = targets.Count;
                    PrepareRenderingLayers(targets, stage, p.Root, assets)();
                    p.Layers = targets.Count == before ? "渲染层保持" : "补入渲染层";
                    var skills = SkillsFor(p, p.Patch == null ? p.Source : assets);
                    p.Skills = string.Join("\n", skills.Differences);
                    var current = Managed(local);
                    var final = Managed(assets);
                    var incoming = Managed(p.Source);
                    p.Impact = current.Keys.Union(final.Keys).OrderBy(x => x, StringComparer.Ordinal).Select(key =>
                    {
                        current.TryGetValue(key, out var c);
                        final.TryGetValue(key, out var f);
                        incoming.TryGetValue(key, out var n);
                        return (f == null ? "删除" : c == null ? "新增" : c == f ? "保留" : "修改") +
                            "    " + key + (c != null && n != c ? "    · 本地与目标不同" : "");
                    }).ToArray();
                    return new Projection(assets, final);
                });
                Verify(p);
                p.Candidate = projection;
            }

            private static EmberAISkillInstaller.TemplatePreview SkillsFor(Plan p, string assets)
            {
                string previous = p.Action == Mode.First ? null : ResolveActiveDeployment(ReadPatchDeploymentData(p.Root)).templateId;
                var skills = PreviewSkills(p.Root, assets, p.Target, previous);
                EmberAISkillInstaller.ValidateTemplatePreview(skills);
                if (skills.Differences.Count > 0 && p.Target.contentHash != p.Target.versionedContentHash)
                    throw new InvalidOperationException("模板 Skill 变更需要已封存目标。");
                return skills;
            }
        }
    }
}
