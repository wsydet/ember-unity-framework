// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>项目中心无模态 JSON 协议。查询不重放写入；正式文件事务仍由原服务拥有。</summary>
    [InitializeOnLoad]
    public static class EmberProjectOperationService
    {
        #region 内部参数
        private static readonly string _domain = Guid.NewGuid().ToString("N");
        private static EmberOperationResult _preview;
        private static readonly HashSet<string> _scheduled = new HashSet<string>();
        private static readonly string[] ACTIONS = { "save", "load", "bump", "derived_adapt", "parent_sync", "template_skills", "general_skills_check", "general_skill_install", "scene_restore", "unload" };
        private static EmberOperationResult _unloadPreview;
        private static readonly string[] ROOTS = { "Game", "Resources", "Ember/Editor", "Settings", "GameResource" };
        internal static string TestRoot;
        internal static Func<EmberOperationRequest, EmberOperationResult> PreviewForTest;
        internal static Action<EmberOperationRequest> CommitForTest;
        internal static Action AfterCommitForTest;
        internal static (DateTime start, DateTime finish, DateTime reload)? CompileForTest;
        private static string Root => TestRoot ?? Path.GetFullPath(Directory.GetParent(Application.dataPath).FullName);
        private static string Package => TestRoot == null ? Path.GetFullPath(EmberEditorMetadataCache.Package.resolvedPath) : Path.Combine(TestRoot, "Package");
        public static int ProtocolVersion => 1;
        private sealed class Plan
        {
            internal EmberOperationResult Result;
            internal TemplateInfo Template;
            internal string DefaultsReview;
            internal TemplateSyncPlan Parent;
            internal EmberAISkillInstaller.TemplatePreview Skills;
            internal EmberOperationResult ParentOperation;
            internal EmberTemplateUnload Unload;
        }
        [Serializable] private sealed class DefaultsDetail { public string review; }
        [Serializable] private sealed class Capabilities
        {
            public int protocolVersion = 1;
            public string capability = "template-maintenance-v1", projectRoot, packagePath, frameworkVersion;
            public bool sourceProject;
            public string[] actions;
            public string[] incrementalPreviewActions = { "load", "scene_restore", "unload" };
        }
        #endregion

        #region 生命周期
        static EmberProjectOperationService()
        {
            EmberProjectOperationGate.PendingOperationResolver = FindPendingOperation;
            UnityEditor.Compilation.CompilationPipeline.compilationStarted += _ =>
            {
                SessionState.SetString("Ember.Operations.CompileStart", DateTime.UtcNow.ToString("o"));
                SessionState.SetBool("Ember.Operations.CompileError", false);
            };
            UnityEditor.Compilation.CompilationPipeline.assemblyCompilationFinished += (path, messages) =>
            {
                if (messages.Any(m => m.type == UnityEditor.Compilation.CompilerMessageType.Error))
                    SessionState.SetBool("Ember.Operations.CompileError", true);
            };
            UnityEditor.Compilation.CompilationPipeline.compilationFinished += _ =>
                SessionState.SetString("Ember.Operations.CompileFinish", DateTime.UtcNow.ToString("o"));
            AssemblyReloadEvents.beforeAssemblyReload += () =>
                SessionState.SetString("Ember.Operations.BeforeReload", DateTime.UtcNow.ToString("o"));
        }
        #endregion

        #region 内部方法
        internal static bool IsSource(bool validateTree = true)
        {
            if (!EmberProjectSetup.IsEmbeddedPackage() || Package != Path.GetFullPath(Path.Combine(Root, "Packages/com.ember"))) return false;
            if (validateTree) EmberTemplateTransaction.ValidateDirectorySafety(Package);
            else EmberTemplateTransaction.ValidatePathLinks(Package);
            return File.Exists(Path.Combine(Root, ".agents/skills/catalog.json"))
                && File.Exists(Path.Combine(Root, "scripts/upm-bump-version.ps1"))
                && (Directory.Exists(Path.Combine(Root, ".git")) || File.Exists(Path.Combine(Root, ".git")));
        }
        private static EmberOperationRequest Parse(string json)
        {
            var request = JsonUtility.FromJson<EmberOperationRequest>(json);
            if (request == null || request.schemaVersion != 1 || !ACTIONS.Contains(request.action))
                throw new ArgumentException("未知 schemaVersion 或 action。");
            if (string.IsNullOrEmpty(request.projectRoot) || Path.GetFullPath(request.projectRoot) != Root)
                throw new ArgumentException("projectRoot 与真实工程不匹配。");
            request.projectRoot = Root;
            request.parameters ??= new EmberOperationParameters();
            if (request.parameters.structureMigration && request.action != "save")
                throw new ArgumentException("结构迁移仅适用于 save。");
            if (request.action != "bump" && request.action != "derived_adapt" && !string.IsNullOrEmpty(request.parameters.sceneMigrationJson))
                throw new ArgumentException("EMB-2113 场景迁移声明仅适用于 bump 或 derived_adapt。");
            if (request.parameters.bumpField < 0 || request.parameters.bumpField > 2)
                throw new ArgumentException("bumpField 只允许 0/1/2。");
            if (request.parameters.versionPolicy != "seal_changed" && request.parameters.versionPolicy != "explicit_target")
                throw new ArgumentException("未知 versionPolicy。");
            if (request.parameters.sceneRestorePolicy != "restore_parked" && request.parameters.sceneRestorePolicy != "confirm_existing_targets")
                throw new ArgumentException("未知 sceneRestorePolicy。");
            if (request.action != "scene_restore" && request.parameters.sceneRestorePolicy != "restore_parked")
                throw new ArgumentException("sceneRestorePolicy只适用于scene_restore。");
            if (request.action != "general_skills_check" && (request.targetIds == null || request.targetIds.Length != 1))
                throw new ArgumentException("一次操作必须指定一个目标；批次逐项记录结果。");
            if (request.action == "general_skills_check" && request.targetIds?.Length > 0)
                throw new ArgumentException("通用技能检查不接受模板目标。");
            if (request.action == "unload")
            {
                if (TestRoot != null || !IsSource(false)) throw new InvalidOperationException("卸载仅限框架源码工程。");
                EmberTemplateUnload.ValidateRequest(request);
            }
            return request;
        }
        private static string RequestKey(EmberOperationRequest request)
        {
            var copy = JsonUtility.FromJson<EmberOperationRequest>(JsonUtility.ToJson(request));
            copy.operationId = null; copy.previewToken = null;
            // 授权也属于同 ID 的参数，不能借重入扩大授权。
            return EmberProjectOperationJournal.Digest(JsonUtility.ToJson(copy));
        }
        internal static void VerifyDerivedDirty(string id, string[] expected, params string[] copies)
        {
            var request = new EmberOperationRequest { action = "derived_adapt", targetIds = new[] { id } };
            var current = Dirty(request, out var approved, copies);
            RequireDerivedProofs(expected, current, approved);
        }

        internal static void RequireDerivedProofs(string[] expected, string[] current, string[] approved)
        {
            if (expected == null || !expected.SequenceEqual(approved) || !current.SequenceEqual(approved))
                throw new IOException("stale_preview:字体、场景或作者资产漂移 " + string.Join(", ", current.Except(approved)));
        }

        private static string[] Dirty(EmberOperationRequest request, out string[] readOnly, params string[] copies)
        {
            var approved = new List<string>();
            if (request.action != "unload" && request.action != "derived_adapt" && request.action != "save" && request.action != "load" && request.action != "template_skills" && request.action != "scene_restore"
                && !(request.action == "parent_sync" && EmberProjectSetup.GetEditingTemplate()?.templateId == request.targetIds[0]))
            {
                readOnly = EmberProjectDirtyAssets.ReadOnly(request.action, request.targetIds?.FirstOrDefault());
                return Array.Empty<string>();
            }
            var dirty = new List<string>();
            if (request.action == "unload")
            {
                foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                    if (window && window.hasUnsavedChanges) dirty.Add("窗口草稿 " + window.GetType().FullName);
                try { EmberExtensionPanel.RequireCleanDraft(); }
                catch (Exception error) { dirty.Add("扩展草稿 " + error.Message); }
            }
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.isDirty) dirty.Add("scene:" + scene.path + ":" + scene.handle);
            }
            var prefab = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefab != null && prefab.scene.isDirty) dirty.Add("prefab:" + prefab.assetPath);
            foreach (var asset in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (asset == null || !EditorUtility.IsPersistent(asset) || !EditorUtility.IsDirty(asset)) continue;
                string path = AssetDatabase.GetAssetPath(asset);
                if (ROOTS.Any(p => path.StartsWith("Assets/" + p + "/", StringComparison.Ordinal)) ||
                    request.action == "unload" && path == EmberProjectSetup.EditingRecordPath)
                {
                    string description = EmberProjectDirtyAssets.Describe(asset);
                    if (request.action == "derived_adapt")
                    {
                        bool ok = EmberDerivedFontGuard.Inspect(asset, request.targetIds?.FirstOrDefault(), out var proof, copies);
                        description += proof;
                        if (ok) approved.Add(description);
                    }
                    dirty.Add(description);
                }
            }
            if (request.action == "derived_adapt")
                readOnly = approved.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
            else readOnly = EmberProjectDirtyAssets.ReadOnly(request.action, request.targetIds?.FirstOrDefault());
            return dirty.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        }
        private static string Raw(string path)
            => string.Join("\n", EmberTemplateRawTree.Capture(path).Nodes.Select(p => p.Key + "\t" + p.Value));
        private static SortedSet<string> InputPaths(EmberOperationRequest request, EmberOperationResult result)
        {
            var paths = new SortedSet<string>(StringComparer.Ordinal)
            {
                Path.Combine(Root, "Assets/Editor/EmberEditingTemplate.json"),
                Path.Combine(Root, EmberProjectSetup.EditingRecordPath + ".meta"),
                Path.Combine(Root, "Assets/Editor/EmberDeployedTemplates.json"),
                Path.Combine(Root, ".agents/ember-ai-skills.json"),
                Path.Combine(Root, ".agents/skills"),
                Path.Combine(Root, "ProjectSettings/EmberProjectSkills"),
                Path.Combine(Root, EmberExtensionProject.ConfigurationPath),
                Path.Combine(Root, EmberExtensionProject.DefaultsPath),
                Path.Combine(Root, EmberExtensionDocuments.CatalogPath)
            };
            if (request.action == "derived_adapt" || request.action == "save" || request.action == "load" || request.action == "template_skills"
                || request.action == "parent_sync" && EmberProjectSetup.GetEditingTemplate()?.templateId == request.targetIds[0])
                foreach (string name in ROOTS)
                {
                    paths.Add(Path.Combine(Root, "Assets", name));
                    paths.Add(Path.Combine(Root, "Assets", name) + ".meta");
                }
            if (result.targetIds != null && request.action != "general_skill_install")
                foreach (string id in result.targetIds)
                {
                    string assets = EmberProjectSetup.GetTemplateAssetsPath(id);
                    paths.Add(Path.GetDirectoryName(assets));
                    var template = result.identities?.Length > 0 ? JsonUtility.FromJson<TemplateInfo>(result.identities[0]) : null;
                    paths.Add(Path.Combine(Root, "ProjectSettings/EmberExtensions." + id + ".json"));
                    if (!string.IsNullOrEmpty(template?.parentId))
                        foreach (var ancestor in EmberProjectSetup.MaintenanceChain(template).Skip(1))
                            paths.Add(Path.GetDirectoryName(EmberProjectSetup.GetTemplateAssetsPath(ancestor.id)));
                }
            return paths;
        }

        private static string Fingerprint(EmberOperationRequest request, EmberOperationResult result,
            Dictionary<string, string> snapshot = null)
        {
            var text = new StringBuilder();
            text.Append(Root).Append('\n').Append(Package).Append('\n').Append(EmberProjectSetup.GetFrameworkVersion())
                .Append('\n').Append(typeof(EmberProjectOperationService).Module.ModuleVersionId).Append('\n');
            text.Append(request.action).Append(JsonUtility.ToJson(request.parameters));
            if (request.action == "load" || request.action == "scene_restore")
                text.Append(EmberProjectLoadSceneLifecycle.Intent(result)).Append(result.sceneSession).Append(result.sceneEpoch);
            if (request.action == "scene_restore") text.Append(result.loadedBusinessFingerprint);
            if (request.action == "load") text.Append(EmberBuildSceneRegistry.EditingLoadFingerprint());
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic
                && (a.GetName().Name.StartsWith("Ember", StringComparison.Ordinal) || a.GetName().Name.StartsWith("Game", StringComparison.Ordinal)))
                .OrderBy(a => a.FullName, StringComparer.Ordinal))
                text.Append(assembly.FullName).Append(assembly.ManifestModule.ModuleVersionId);
            text.Append(string.Join("\n", EmberExtensionDocuments.EnabledScopes.OrderBy(x => x, StringComparer.Ordinal)));
            var paths = InputPaths(request, result);
            if (request.action == "load" && snapshot == null) snapshot = new EmberOperationInputScan(paths).Read();
            int completed = 0;
            if (request.action == "load") EmberTemplateLoadProgress.Report("核对输入路径", completed, paths.Count);
            foreach (string path in paths)
            {
                text.Append('\n').Append(path).Append('\n').Append(snapshot == null ? Raw(path) : snapshot[path]);
                if (request.action == "load") EmberTemplateLoadProgress.Report("核对输入路径", ++completed, paths.Count);
            }
            text.Append('\n').Append(string.Join("\n", result.dirtyObjects ?? Array.Empty<string>())).Append(result.detailJson);
            if (request.action == "derived_adapt")
                text.Append("\nreadOnly\n").Append(string.Join("\n", result.readOnlyDirtyObjects ?? Array.Empty<string>()));
            return EmberProjectOperationJournal.Digest(text.ToString());
        }
        private static string[] Recoveries() => ScanRecoveries(Root, Package);

        private static string[] ScanRecoveries(string project, string package)
        {
            var found = new List<string>();
            found.AddRange(EmberUnloadJournal.Unresolved(project));
            foreach (string root in new[] { Path.Combine(project, "Temp"), Path.Combine(package, "Templates~"),
                Path.Combine(project, "ProjectSettings"), Path.Combine(project, ".agents"), Path.Combine(project, "Assets/Editor") }
                .Concat(ROOTS.Select(p => Path.Combine(project, "Assets", p))))
            {
                if (!Directory.Exists(root)) continue;
                EmberTemplateTransaction.ValidateDirectorySafety(root);
                found.AddRange(Directory.GetFiles(root, "commit-recovery-*.json", SearchOption.AllDirectories));
                found.AddRange(Directory.GetFileSystemEntries(root, "*.ember-backup~", SearchOption.AllDirectories));
            }
            return found.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        }
        private static Plan Build(EmberOperationRequest request)
        {
            var plan = new Plan();
            foreach (string stage in BuildSteps(request, plan)) EmberTemplateLoadProgress.Report(stage);
            return plan;
        }

        private static IEnumerable<string> BuildSteps(EmberOperationRequest request, Plan plan, bool incremental = false)
        {
            bool restore = request.action == "scene_restore";
            if (request.action == "load" || restore) yield return "复核工程与未保存内容";
            Dictionary<string, string> snapshot = null;
            if (PreviewForTest != null) { plan.Result = PreviewForTest(request); yield break; }
            EmberEditorMetadataCache.ValidateNow();
            bool background = incremental && (restore || request.action == "load" || request.action == "unload");
            string[] recoveries = null;
            if (background)
            {
                yield return "检查包来源及恢复资料";
                string project = Root, package = Package;
                var check = Task.Run(() =>
                {
                    EmberTemplateTransaction.ValidateDirectorySafety(package);
                    return ScanRecoveries(project, package);
                });
                while (!check.IsCompleted) yield return null;
                recoveries = check.GetAwaiter().GetResult();
            }
            else if (restore) yield return "检查包来源及恢复资料";
            var result = new EmberOperationResult
            {
                action = request.action, projectRoot = Root, packagePath = Package,
                frameworkVersion = EmberProjectSetup.GetFrameworkVersion(), sourceProject = IsSource(!background),
                status = "preview", targetIds = request.targetIds ?? Array.Empty<string>(), dirtyObjects = Dirty(request, out var readOnly),
                backupSkillIds = Array.Empty<string>(), recoveryPaths = recoveries ?? Recoveries()
            };
            result.readOnlyDirtyObjects = readOnly;
            plan.Result = result;
            var blockers = new List<string>(); var changes = new List<EmberOperationDifference>();
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                blockers.Add("editor_busy");
            if (result.dirtyObjects.Except(result.readOnlyDirtyObjects).Any()) blockers.Add("dirty_content:先具名保存作者内容，再重新预览；服务不全局保存。");
            if (result.recoveryPaths.Length > 0) blockers.Add("recovery_required");
            if (request.action == "unload")
            {
                EmberProjectOperationGate.EnsureAvailable();
                if (!result.sourceProject) throw new InvalidOperationException("卸载仅限源码工程。");
                blockers.AddRange(result.dirtyObjects.Except(result.readOnlyDirtyObjects));
                plan.Unload = new EmberTemplateUnload(result);
                foreach (var step in plan.Unload.Preview(blockers, changes, incremental)) yield return step;
                result.differences = changes.ToArray();
                result.blockers = blockers.ToArray();
                result.status = blockers.Count > 0 ? "needs_decision" : changes.Count == 0 ? "no_change" : "preview";
                result.inputFingerprint = EmberProjectOperationJournal.Digest(JsonUtility.ToJson(result));
                yield break;
            }
            if (request.action == "general_skills_check") changes.Add(new EmberOperationDifference { path = "catalog", kind = "download:" + request.parameters.revision });
            else if (request.action == "general_skill_install")
            {
                result.detailJson = EmberAISkillOperationService.PreviewInstall(request.parameters.catalogTicket, request.targetIds[0], result.frameworkVersion);
                string reason = EmberAISkillOperationService.GetInstallBlockReason(request.parameters.catalogTicket, request.targetIds[0], result.frameworkVersion);
                if (reason != null) blockers.Add(reason);
                if (EmberAISkillOperationService.NeedsBackup(request.parameters.catalogTicket, request.targetIds[0], result.frameworkVersion))
                    result.backupSkillIds = new[] { request.targetIds[0] };
                // 门面保留结构化每项 blocker；由同一实际预览绑定并在提交前复核。
                changes.Add(new EmberOperationDifference { path = request.targetIds[0], kind = "general_skill_install" });
            }
            else if (request.action == "scene_restore")
            {
                yield return "核对原加载记录和模板身份";
                var parent = EmberProjectOperationJournal.Read(Root, request.parameters.parentOperationId)
                    ?? throw new InvalidOperationException("scene_restore缺少真实父Load操作。");
                if (parent.action != "load" || !parent.targetIds.SequenceEqual(request.targetIds))
                    throw new InvalidOperationException("scene_restore目标与父Load不匹配。");
                plan.ParentOperation = parent;
                result.identities = parent.identities;
                var scan = new EmberOperationInputScan(InputPaths(request, result).Concat(EmberProjectLoadSceneLifecycle.BusinessPaths(Root)),
                    incremental ? () => ScanRecoveries(result.projectRoot, result.packagePath) : (Func<string[]>)null);
                while (incremental && !scan.Completed)
                {
                    scan.ShowProgress();
                    yield return null;
                }
                snapshot = scan.Read();
                if (incremental)
                {
                    var latestParent = EmberProjectOperationJournal.Read(Root, request.parameters.parentOperationId);
                    if (latestParent == null || JsonUtility.ToJson(parent) != JsonUtility.ToJson(latestParent))
                        throw new IOException("stale_preview:场景复核期间父操作发生变化。");
                }
                EmberTemplateLoadProgress.Report("核对场景、业务指纹与停车归属");
                // 最后一次让出后再读 Unity 状态，直到恢复完成不再跨帧。
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                    blockers.Add("editor_busy");
                if (!Dirty(request, out var latest).SequenceEqual(result.dirtyObjects)
                    || !latest.SequenceEqual(result.readOnlyDirtyObjects))
                    blockers.Add("dirty_content_changed");
                if (incremental && scan.RecoveryPaths.Length > 0) blockers.Add("recovery_required");
                result.loadedBusinessFingerprint = EmberProjectLoadSceneLifecycle.BusinessState(Root, snapshot);
                EmberProjectLoadSceneLifecycle.PlanRestore(parent, result, blockers, changes,
                    request.parameters.sceneRestorePolicy, result.loadedBusinessFingerprint);
            }
            else
            {
                string id = request.targetIds[0];
                plan.Template = EmberProjectSetup.GetTemplates().Find(t => t.id == id)
                    ?? throw new InvalidOperationException("未知模板 ID。");
                var template = plan.Template;
                if (request.action == "load") yield return "校验目标模板与继承关系";
                if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(EmberProjectSetup.GetTemplateAssetsPath(id), out var storedHash, out var storedError)
                    || storedHash != template.contentHash) blockers.Add("stored_content_mismatch:" + storedError);
                var graphIssue = EmberProjectSetup.ValidateTemplateGraph().Find(i => i.TemplateId == id);
                if (graphIssue != null) blockers.Add(graphIssue.Message);
                result.identities = new[] { JsonUtility.ToJson(template), JsonUtility.ToJson(EmberProjectSetup.GetEditingTemplate()), JsonUtility.ToJson(EmberProjectSetup.GetActiveDeployedTemplate()) };
                result.beforeIdentities = result.identities;
                if (request.action != "template_skills" && !result.sourceProject) blockers.Add("unsupported_context:仅框架源码项目可维护模板。");
                if (request.action == "save")
                {
                    EmberProjectSetup.CheckSignedDefaults(Application.dataPath, template);
                    EmberProjectSetup.GuardAuthorSave(template, request.parameters.structureMigration);
                    var report = EmberProjectValidationService.CompareEditingTemplate(id);
                    changes.AddRange(report.Issues.Where(i => i.Severity == EmberValidationSeverity.Difference)
                        .Select(i => new EmberOperationDifference { path = i.AssetPath, kind = i.Message }));
                }
                else if (request.action == "bump")
                {
                    if (request.parameters.versionPolicy == "explicit_target")
                    {
                        if (!Version.TryParse(request.parameters.targetVersion, out var target) || target.Build < 0 || target.Revision != -1)
                            blockers.Add("explicit_target 需要三段 targetVersion。");
                        else if (target < Version.Parse(template.version)) blockers.Add("targetVersion 不能回退。");
                        else if (target == Version.Parse(template.version) && template.contentHash != template.versionedContentHash)
                            blockers.Add("same_target_unsealed:目标版本已存在，不能用同版号封存新的内容；请选择向前版本。");
                        else if (target > Version.Parse(template.version) || template.contentHash != template.versionedContentHash)
                            changes.Add(new EmberOperationDifference { path = id + "/template.json", kind = "seal:" + request.parameters.targetVersion });
                    }
                    else if (template.contentHash != template.versionedContentHash)
                        changes.Add(new EmberOperationDifference { path = id + "/template.json", kind = "bump:" + request.parameters.bumpField });
                    var declaration = request.parameters.sceneMigrationJson;
                    if (changes.Count == 0 && !string.IsNullOrEmpty(declaration))
                        blockers.Add("EMB-2113 无版本变化，不能添加迁移声明。");
                    if (changes.Count > 0)
                    {
                        var updated = request.parameters.versionPolicy == "explicit_target"
                            ? EmberTemplateInheritanceEngine.BuildVersionedMetadata(template, request.parameters.targetVersion)
                            : EmberTemplateInheritanceEngine.BuildBumpedMetadata(template, request.parameters.bumpField);
                        var assets = EmberProjectSetup.GetTemplateAssetsPath(id);
                        var check = EmberTemplateInheritanceEngine.ValidateSealStructureChange(
                            template, updated, Path.GetDirectoryName(assets), assets, declaration);
                        if (check.Blocked) blockers.Add(check.Message);
                        if (check.Candidate != null) result.detailJson = JsonUtility.ToJson(check.Candidate);
                        plan.DefaultsReview = EmberProjectSetup.ReviewVersionDefaults(template, updated);
                        if (plan.DefaultsReview != null)
                        {
                            if (check.Candidate != null) blockers.Add("首次结构迁移需要独立审核默认组合。");
                            else result.detailJson = JsonUtility.ToJson(new DefaultsDetail { review = plan.DefaultsReview });
                            foreach (var file in new[] { EmberExtensionProject.DefaultsPath, id + "/" + EmberExtensionProject.DefaultsPath,
                                id + "/" + EmberTemplateBaseline.SealManifestFileName, "Assets/Editor/EmberEditingTemplate.json" })
                                changes.Add(new EmberOperationDifference { path = file, kind = "seal_defaults" });
                        }
                        foreach (var path in check.MigrationPaths)
                            changes.Add(new EmberOperationDifference { path = id + "/Assets/" + path, kind = "seal_added" });
                    }
                }
                else if (request.action == "derived_adapt")
                {
                    EmberProjectSetup.PreviewDerived(template, request.parameters, changes, blockers, result);
                }
                else if (request.action == "parent_sync")
                {
                    if (EmberProjectSetup.GetEditingTemplate()?.templateId == id)
                    {
                        var report = EmberProjectValidationService.CompareEditingTemplate(id);
                        if (report.DifferenceCount > 0) blockers.Add("editing_changes:先保存或保护作者副本，再同步父级。");
                        if (EmberProjectValidationService.HasUnsavedScenes()
                            || result.dirtyObjects.Except(result.readOnlyDirtyObjects).Any()) blockers.Add("dirty_content");
                    }
                    plan.Parent = EmberProjectSetup.ComputeParentSyncPreviewPlan(id);
                    foreach (var selected in request.parameters.choices ?? Array.Empty<EmberOperationChoice>())
                        if (!plan.Parent.Changes.Any(c => c.UnitPath == selected.path && c.IsConflict))
                            blockers.Add("unsupported_selection_path:choices只接受当前计划中的真实冲突：" + selected.path);
                    if (plan.Parent.Status != TemplateSyncStatus.Synced && plan.Parent.Status != TemplateSyncStatus.Root)
                    {
                        if (!plan.Parent.IsEligible) blockers.Add(plan.Parent.Error ?? plan.Parent.Status.ToString());
                        foreach (var change in plan.Parent.Changes)
                            foreach (var file in change.Files)
                                changes.Add(new EmberOperationDifference { path = change.UnitPath, kind = change.Kind.ToString(), conflict = change.IsConflict,
                                    oldHash = file.OldHash, incomingHash = file.ParentHash, localHash = file.ChildHash, choice = Choice(request, change).ToString() });
                        if (plan.Parent.Changes.Any(c => c.IsConflict && Choice(request, c) == TemplateConflictChoice.Unresolved)) blockers.Add("unresolved_conflicts");
                        if (changes.Count == 0) changes.Add(new EmberOperationDifference { path = id + "/parent", kind = "parent_pointer" });
                    }
                }
                else
                {
                    if (request.action == "load")
                    {
                        yield return "检查模板 Skill 与所有权";
                        plan.Skills = EmberProjectSetup.PreviewLoadSkills(id);
                        string review = EmberExtensionProject.ReviewLoadBindings(template);
                        if (review.Length != 0) result.detailJson = JsonUtility.ToJson(new DefaultsDetail { review = review });
                        try { EmberBuildSceneRegistry.PlanEditingLoad(EmberProjectSetup.GetTemplateAssetsPath(id), template, changes); }
                        catch (Exception error) { blockers.Add("load_scene_registration:" + error.Message); }
                        EmberTemplateLoadProgress.Report("核对共享字体目录与 GUID");
                        EmberTemplateUnload.CheckLoadFolder(Root, EmberProjectSetup.GetTemplateAssetsPath(id));
                        yield return "比对项目与模板文件";
                        var report = new EmberProjectValidationReport();
                        EmberProjectValidationService.CompareFiles(Application.dataPath, EmberProjectSetup.GetTemplateAssetsPath(id), report, false);
                        changes.AddRange(report.Issues.Where(i => i.Severity == EmberValidationSeverity.Difference)
                            .Select(i => new EmberOperationDifference { path = i.AssetPath, kind = i.Message }));
                        changes.Add(new EmberOperationDifference { path = "Assets/Editor/EmberEditingTemplate.json", kind = "load_identity" });
                        if (!File.Exists(EmberProjectSetup.EditingRecordPath + ".meta"))
                            changes.Add(new EmberOperationDifference { path = EmberProjectSetup.EditingRecordPath + ".meta", kind = "create_identity_meta" });
                        yield return "核对场景与输入指纹";
                        var inputs = new EmberOperationInputScan(InputPaths(request, result));
                        while (incremental && !inputs.Completed)
                        {
                            inputs.ShowProgress();
                            yield return null;
                        }
                        snapshot = inputs.Read();
                        EmberProjectLoadSceneLifecycle.PlanLoad(request, result, blockers, changes);
                    }
                    else
                    {
                        plan.Skills = EmberProjectSetup.PreviewCurrentTemplateSkills();
                        if (plan.Skills.TemplateId != id) blockers.Add("target_is_not_current_template");
                    }
                    blockers.AddRange(plan.Skills.Errors);
                    if (plan.Skills.HasChanges || plan.Skills.HasUnsyncedSkills)
                        changes.AddRange(plan.Skills.Differences.Select(d => new EmberOperationDifference { path = d, kind = "template_skill" }));
                    if (plan.Skills.NeedsBackupConfirmation) result.backupSkillIds = plan.Skills.BackupSkillIds;
                    result.reloadSessionRequired = plan.Skills.HasChanges;
                }
            }
            foreach (string protect in request.parameters.protectedPaths ?? Array.Empty<string>())
                if (changes.Any(c => c.path == protect || c.path.StartsWith(protect.TrimEnd('/') + "/", StringComparison.Ordinal)))
                    blockers.Add("protected_path:" + protect);
            result.differences = changes.ToArray(); result.blockers = blockers.ToArray();
            result.status = blockers.Count > 0 ? "needs_decision" : changes.Count == 0 ? "no_change" : "preview";
            result.inputFingerprint = Fingerprint(request, result, snapshot);
        }
        private static TemplateConflictChoice Choice(EmberOperationRequest request, TemplateChange change)
        {
            var choice = request.parameters.choices?.SingleOrDefault(c => c.path == change.UnitPath);
            if (choice == null) return change.RecommendedChoice;
            if (!Enum.TryParse(choice.choice, out TemplateConflictChoice value)) throw new ArgumentException("未知冲突选择。");
            return value;
        }
        private static void CheckAuthorization(EmberOperationRequest request, Plan plan)
        {
            var auth = request.authorization;
            if (string.IsNullOrWhiteSpace(auth?.source) || auth.actions == null || !auth.actions.Contains(request.action)
                || (request.targetIds ?? Array.Empty<string>()).Except(auth.targetIds ?? Array.Empty<string>()).Any())
                throw new InvalidOperationException("needs_decision:需要已有用户授权来源、具名动作和目标。");
            if (plan.Result.backupSkillIds.Except(auth.backupSkillIds ?? Array.Empty<string>()).Any())
                throw new InvalidOperationException("needs_decision:具名 owned Skill 备份尚未授权。");
            if ((plan.Result.differences ?? Array.Empty<EmberOperationDifference>()).Select(d => d.path)
                .Except(auth.paths ?? Array.Empty<string>()).Any())
                throw new InvalidOperationException("needs_decision:预览中的具名增改删路径尚未包含在授权范围。");
        }
        private static void Schedule(Action action)
        {
            EditorApplication.CallbackFunction pending = null;
            pending = () => { EditorApplication.update -= pending; action(); };
            EditorApplication.update += pending;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private static void Execute(EmberOperationRequest request, EmberOperationResult result, bool incremental = true)
        {
            if (!_scheduled.Contains(request.operationId)) return;
            var durable = EmberProjectOperationJournal.Read(request.projectRoot, request.operationId);
            if (durable == null || durable.status != "accepted" || durable.domainId != _domain) return;
            var plan = new Plan();
            var steps = BuildSteps(request, plan, incremental).GetEnumerator();
            EmberTemplateLoadProgress progress = null;
            Advance();

            void Advance()
            {
                bool entered = false, queued = false;
                try
                {
                    EmberProjectOperationGate.Enter(request.operationId); entered = true;
                    if (result.status == "accepted")
                    {
                        if (request.action == "load" || request.action == "scene_restore" || request.action == "unload")
                            progress = EmberTemplateLoadProgress.Begin(request.targetIds[0], result, request.action == "scene_restore");
                        EmberProjectOperationJournal.Phase(result, "validating");
                    }
                    while (steps.MoveNext())
                    {
                        if (steps.Current != null) EmberTemplateLoadProgress.Report(steps.Current);
                        if (!incremental) continue;
                        Schedule(Advance);
                        queued = true;
                        return;
                    }
                    Run();
                }
                catch (Exception error) { Fail(error); }
                finally
                {
                    if (entered) EmberProjectOperationGate.Exit();
                    // 跨帧只保留 Reserve，其他 GUI / Apply 不能借用当前执行者的写权限。
                    if (!queued)
                    {
                        progress?.Dispose();
                        steps.Dispose();
                        Finish();
                    }
                }
            }

            void Run()
            {
                if (plan.Result.inputFingerprint != result.inputFingerprint)
                { EmberProjectOperationJournal.Phase(result, "stale_preview"); return; }
                CheckAuthorization(request, plan);
                if (plan.Result.blockers.Length > 0) { result.blockers = plan.Result.blockers; EmberProjectOperationJournal.Phase(result, "needs_decision"); return; }
                if (plan.Result.status == "no_change") { EmberProjectOperationJournal.Phase(result, "no_change"); return; }
                EmberProjectOperationJournal.Phase(result, "preparing");
                if (request.action == "scene_restore" && CommitForTest == null)
                {
                    if (plan.ParentOperation.sceneRestoreOperationId != request.operationId)
                        throw new IOException("stale_preview:父操作的场景恢复请求已变化。");
                    EmberTemplateLoadProgress.Report("校验通过，准备恢复场景 · 打开场景时 MCP 可能暂停");
                    if (request.parameters.sceneRestorePolicy == "confirm_existing_targets") EmberProjectLoadSceneLifecycle.ConfirmExistingTargets(plan.ParentOperation);
                    else EmberProjectLoadSceneLifecycle.Restore(plan.ParentOperation);
                    result.sceneStatus = plan.ParentOperation.sceneStatus; result.actualScenes = plan.ParentOperation.actualScenes;
                    result.parentOperationId = plan.ParentOperation.operationId;
                    result.cleanupStatus = "completed";
                    if (plan.ParentOperation.filesCommitted && !EmberProjectLoadSceneLifecycle.Pending(plan.ParentOperation)) EmberProjectOperationJournal.Phase(plan.ParentOperation, "completed");
                    else EmberProjectOperationJournal.Write(Root, plan.ParentOperation);
                    EmberProjectOperationJournal.Phase(result, EmberProjectLoadSceneLifecycle.Pending(plan.ParentOperation) ? "scene_cleanup_pending" : "completed");
                    return;
                }
                if (request.action == "general_skills_check")
                {
                    result.detailJson = EmberAISkillOperationService.BeginCheck(request.parameters.revision);
                    EmberProjectOperationJournal.Phase(result, "downloading");
                    EditorApplication.update += PollDownloads;
                    return;
                }
                if (request.action == "load" && CommitForTest == null)
                {
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
                        || !Dirty(request, out var readOnly).SequenceEqual(plan.Result.dirtyObjects)
                        || !readOnly.SequenceEqual(plan.Result.readOnlyDirtyObjects))
                        throw new IOException("stale_preview:准备期间编辑器或未保存内容变化。");
                    EmberTemplateLoadProgress.Report("记录业务现场并停放场景 · 同步提交期间 MCP 可能暂停");
                    result.loadedBusinessFingerprint = EmberProjectLoadSceneLifecycle.BusinessState(Root);
                    EmberProjectLoadSceneLifecycle.Park(result);
                }
                EmberProjectOperationJournal.Phase(result, "committing");
                EmberProjectOperationGate.ConfigureWriteGuard(() =>
                {
                    EmberTemplateLoadProgress.Report("写入前复核输入与场景 · MCP 可能暂停");
                    var current = JsonUtility.FromJson<EmberOperationResult>(JsonUtility.ToJson(plan.Result));
                    current.dirtyObjects = Dirty(request, out current.readOnlyDirtyObjects);
                    if (request.action == "load") EmberProjectLoadSceneLifecycle.ValidateParked(result);
                    if (request.action == "general_skill_install")
                        current.detailJson = EmberAISkillOperationService.PreviewInstall(request.parameters.catalogTicket, request.targetIds[0], result.frameworkVersion);
                    if (Fingerprint(request, current) != result.inputFingerprint)
                        throw new IOException("stale_preview:暂存期间输入变化，写前拒绝。");
                });
                if (CommitForTest != null) CommitForTest(request);
                else switch (request.action)
                {
                    case "save": EmberProjectSetup.SaveTemplate(plan.Template.id, plan.Template.displayName, plan.Template.description, null, request.parameters.structureMigration); break;
                    case "bump":
                        if (request.parameters.versionPolicy == "explicit_target") EmberProjectSetup.SetTemplateVersion(plan.Template.id, request.parameters.targetVersion, request.parameters.sceneMigrationJson, plan.DefaultsReview);
                        else EmberProjectSetup.BumpTemplateVersion(plan.Template.id, request.parameters.bumpField, request.parameters.sceneMigrationJson, plan.DefaultsReview);
                        break;
                    case "derived_adapt":
                        result.backupPaths = new[] { EmberProjectSetup.CommitDerived(plan.Template, request.parameters, plan.Result.readOnlyDirtyObjects) };
                        break;
                    case "parent_sync":
                        EmberProjectSetup.ApplyParentSync(plan.Parent, plan.Parent.Changes.Where(c => c.IsConflict).ToDictionary(c => c.UnitPath, c => Choice(request, c)),
                            plan.Parent.Changes.Any(c => c.WillChangeChildContent || c.IsConflict && Choice(request, c) == TemplateConflictChoice.AcceptParent)
                                ? request.parameters.bumpField : (int?)null);
                        break;
                    case "unload":
                        plan.Unload.Commit(result, () => Dirty(request, out _));
                        break;
                    case "load":
                        EmberTemplateLoadProgress.Report("准备模板部署");
                        EmberProjectSetup.CommitLoadOperation(plan.Template.id, plan.Skills);
                        break;
                    case "template_skills": EmberProjectSetup.CommitSkillOperation(plan.Skills, true); break;
                    case "general_skill_install": result.detailJson = EmberAISkillOperationService.Install(request.parameters.catalogTicket,
                        request.targetIds[0], plan.Result.detailJson, result.frameworkVersion,
                        request.authorization.backupSkillIds?.Contains(request.targetIds[0]) == true); break;
                }
                EmberTemplateLoadProgress.Report("文件已提交，核对业务身份");
                result.filesCommitted = true;
                if (request.action != "unload") result.cleanupStatus = "completed";
                if (CommitForTest == null && plan.Template != null)
                    result.identities = new[] { JsonUtility.ToJson(EmberProjectSetup.GetTemplates().Find(t => t.id == plan.Template.id)),
                        JsonUtility.ToJson(EmberProjectSetup.GetEditingTemplate()), JsonUtility.ToJson(EmberProjectSetup.GetActiveDeployedTemplate()) };
                if (request.action != "derived_adapt" && request.action != "unload") result.backupPaths = plan.Skills?.LastBackupPath == null ? Array.Empty<string>() : new[] { plan.Skills.LastBackupPath };
                result.recoveryPaths = Recoveries();
                if (result.recoveryPaths.Length > 0) result.cleanupStatus = "pending";
                if (request.action == "load" || request.action == "unload" || request.action == "template_skills")
                { result.importStatus = "pending"; result.compileStatus = request.action != "template_skills" || plan.Skills.ChangesUnityCode ? "pending_verification" : "not_required"; }
                if (request.action == "load" && CommitForTest == null)
                {
                    result.loadedBusinessFingerprint = EmberProjectLoadSceneLifecycle.BusinessState(Root);
                    result.sceneStatus = "awaiting_import_compile";
                }
                // 必须先记文件提交成功，再进入可能触发重载的导入。
                if (result.status != "committed") EmberProjectOperationJournal.Phase(result, "committed");
                else EmberProjectOperationJournal.Write(Root, result);
                AfterCommitForTest?.Invoke();
                if (request.action == "load" || request.action == "unload" || request.action == "template_skills")
                {
                    EmberTemplateLoadProgress.Report("等待 Unity 导入与域重载 · MCP 可能暂停");
                    EmberProjectOperationJournal.Phase(result, "importing");
                    AssetDatabase.Refresh();
                    result.importStatus = "requested";
                    EmberTemplateLoadProgress.Report(request.action == "unload" ? "等待卸载编译验证" : "等待客户端编译验证，之后需恢复场景");
                    EmberProjectOperationJournal.Phase(result, result.compileStatus == "not_required" ? "awaiting_import" : "awaiting_compile");
                }
                else EmberProjectOperationJournal.Phase(result, result.cleanupStatus == "pending" ? "committed_cleanup_pending" : "completed");
            }
            void Fail(Exception error)
            {
                EmberProjectOperationJournal.CaptureError(result, error); result.message = error.Message;
                result.recoveryPaths = Recoveries();
                string status = result.filesCommitted ? "committed_postprocess_failed"
                    : result.recoveryPaths.Length > 0 || error.Data.Contains("EmberRetainStage") ? "recovery_required"
                    : error.ToString().Contains("提交与回滚均失败") ? "interrupted_unknown"
                    : error.Message.StartsWith("stale_preview:", StringComparison.Ordinal) ? "stale_preview"
                    : result.status == "committing" ? "failed_rolled_back" : "needs_decision";
                if (request.action == "load" && CommitForTest == null && EmberProjectLoadSceneLifecycle.Pending(result))
                {
                    if (!result.filesCommitted && status != "recovery_required" && status != "interrupted_unknown")
                    {
                        result.targetScenes = result.scenePlan;
                        result.restoreContext = EmberProjectLoadSceneLifecycle.Context(Root);
                        if (status != "failed_rolled_back" || result.sceneStatus == "parking") result.sceneStatus = "scene_prepare_failed";
                    }
                    if (status == "recovery_required" || status == "interrupted_unknown") result.sceneStatus = "blocked_by_file_recovery";
                }
                if (request.action == "scene_restore" && CommitForTest == null)
                {
                    var parent = EmberProjectOperationJournal.Read(Root, request.parameters.parentOperationId);
                    result.sceneStatus = parent.sceneStatus; result.parentOperationId = parent.operationId;
                    status = "scene_restore_failed";
                }
                EmberProjectOperationJournal.Phase(result, status);
            }
            void Finish()
            {
                _scheduled.Remove(request.operationId);
                if (result.status != "downloading" && result.status != "recovery_required" && result.status != "interrupted_unknown"
                    && !EmberProjectLoadSceneLifecycle.Pending(result) && !EmberUnloadJournal.Pending(result))
                {
                    EmberProjectOperationGate.Release(request.operationId);
                    if (request.action == "scene_restore" && CommitForTest == null)
                    {
                        var parent = EmberProjectOperationJournal.Read(Root, request.parameters.parentOperationId);
                        if (EmberProjectLoadSceneLifecycle.Pending(parent)) EmberProjectOperationGate.Reserve(parent.operationId);
                    }
                }
            }
        }
        private static void PollDownloads()
        {
            string id = EmberProjectOperationGate.Owner;
            if (string.IsNullOrEmpty(id)) { EditorApplication.update -= PollDownloads; return; }
            var result = EmberProjectOperationJournal.Read(Root, id);
            try
            {
                string json = EmberAISkillOperationService.GetCheck(result.detailJson, result.frameworkVersion);
                if (json.Contains("\"status\":\"downloading\"")) return;
                result.detailJson = json;
                EmberProjectOperationJournal.Phase(result, json.Contains("\"status\":\"failed\"") ? "needs_decision" : "completed");
            }
            catch (Exception error) { EmberProjectOperationJournal.CaptureError(result, error); EmberProjectOperationJournal.Phase(result, "interrupted_unknown"); }
            EditorApplication.update -= PollDownloads;
            EmberProjectOperationGate.Release(id);
        }
        private static string Failure(Exception error) => JsonUtility.ToJson(new EmberOperationResult
            { projectRoot = Root, status = "needs_decision", message = error.Message, error = EmberProjectOperationJournal.Error(error), errors = EmberProjectOperationJournal.Errors(error) });
        private static void EnsureNoInterruptedWrites(string sceneParent = null)
        {
            string directory = Path.Combine(Root, ".utmp/ember-project-operations/operations");
            if (!Directory.Exists(directory)) return;
            EmberTemplateTransaction.ValidateDirectorySafety(directory);
            foreach (var value in EmberProjectOperationJournal.ReadForGate(Root, directory))
            {
                if (value.operationId == sceneParent) continue;
                if (EmberUnloadJournal.Pending(value))
                    throw new InvalidOperationException("卸载后处理尚未完成，查询原号 " + value.operationId);
                if (new[] { "accepted", "validating", "preparing", "committing", "recovery_required", "interrupted_unknown", "downloading" }.Contains(value.status))
                    throw new InvalidOperationException("needs_decision:未解决操作 " + value.operationId + " / " + value.status + "，先查询原操作并核恢复资料。");
                if (EmberProjectLoadSceneLifecycle.Pending(value))
                    throw new InvalidOperationException("needs_decision:父Load场景仍未完成：" + value.operationId);
            }
        }
        private static string FindPendingOperation()
        {
            string directory = Path.Combine(Root, ".utmp/ember-project-operations/operations");
            if (!Directory.Exists(directory)) return null;
            EmberTemplateTransaction.ValidateDirectorySafety(directory);
            foreach (var value in EmberProjectOperationJournal.ReadForGate(Root, directory))
            {
                if (new[] { "accepted", "validating", "preparing", "committing", "recovery_required", "interrupted_unknown", "downloading" }.Contains(value.status)
                    || EmberProjectLoadSceneLifecycle.Pending(value) || EmberUnloadJournal.Pending(value)) return value.operationId;
            }
            return null;
        }
        #endregion

        #region 外部方法
        internal static void ExecutePendingForTest(string id)
        {
            var result = EmberProjectOperationJournal.Read(Root, id);
            Execute(Parse(result.requestJson), result, false);
        }
        public static string GetCapabilities() => JsonUtility.ToJson(new Capabilities { projectRoot = Root, packagePath = Package,
            frameworkVersion = EmberProjectSetup.GetFrameworkVersion(), sourceProject = IsSource(), actions = ACTIONS });
        /// <summary>可选分帧预览。返回后按 previewToken 只读查询，完成时生成与同步预览相同的凭据。</summary>
        public static string BeginPreview(string requestJson)
        {
            EmberTemplateLoadProgress progress = null;
            try
            {
                var request = Parse(requestJson);
                bool unload = request.action == "unload";
                if (!unload && request.action != "load" && request.action != "scene_restore")
                    throw new ArgumentException("分帧预览只支持 load、unload 和 scene_restore。");
                if (_scheduled.Contains(EmberProjectOperationGate.Owner) || _preview != null) throw new InvalidOperationException("已有操作或预览在执行。");
                var pending = new EmberOperationResult { projectRoot = Root, action = request.action, targetIds = request.targetIds,
                    previewToken = Guid.NewGuid().ToString("N"), status = "preview_pending" };
                var plan = new Plan();
                var steps = BuildSteps(request, plan, true).GetEnumerator();
                var previewClock = System.Diagnostics.Stopwatch.StartNew();
                if (unload) _unloadPreview = null;
                else progress = EmberTemplateLoadProgress.Begin(request.targetIds[0], pending, request.action == "scene_restore");
                _preview = pending;
                Schedule(Advance);
                return JsonUtility.ToJson(pending);

                void Advance()
                {
                    bool queued = false;
                    try
                    {
                        if (!ReferenceEquals(_preview, pending)) return;
                        if (steps.MoveNext())
                        {
                            if (!ReferenceEquals(_preview, pending)) return;
                            if (steps.Current != null) EmberTemplateLoadProgress.Report(steps.Current);
                            Schedule(Advance);
                            queued = true;
                            return;
                        }
                        if (!ReferenceEquals(_preview, pending)) return;
                        plan.Result.previewToken = pending.previewToken;
                        plan.Result.requestJson = JsonUtility.ToJson(request);
                        progress?.FinishPreview();
                        plan.Result.progress = unload
                            ? new EmberTemplateLoadSnapshot
                            {
                                target = request.targetIds[0], stage = "卸载预览完成", elapsedMs = previewClock.ElapsedMilliseconds,
                                unloadScanMs = plan.Unload?.ScanMs ?? 0, unloadDependenciesMs = plan.Unload?.DependenciesMs ?? 0,
                                unloadGuidMs = plan.Unload?.GuidMs ?? 0,
                                unloadUnityDependenciesMs = plan.Unload?.UnityDependenciesMs ?? 0
                            }
                            : pending.progress;
                        if (unload) _unloadPreview = plan.Result;
                        else EmberProjectOperationJournal.Write(pending.projectRoot, plan.Result, true);
                    }
                    catch (Exception error)
                    {
                        if (!ReferenceEquals(_preview, pending)) return;
                        pending.status = "needs_decision";
                        pending.message = error.Message;
                        pending.blockers = new[] { error.Message };
                        EmberProjectOperationJournal.CaptureError(pending, error);
                        if (unload) _unloadPreview = pending;
                        else EmberProjectOperationJournal.Write(pending.projectRoot, pending, true);
                    }
                    finally
                    {
                        if (!queued)
                        {
                            progress?.Dispose();
                            steps.Dispose();
                            if (ReferenceEquals(_preview, pending)) _preview = null;
                        }
                    }
                }
            }
            catch (Exception error)
            {
                if (progress != null) { progress.Dispose(); _preview = null; }
                return Failure(error);
            }
        }

        public static void CancelUnloadPreview(string previewToken)
        {
            if (_preview?.action == "unload" && _preview.previewToken == previewToken) _preview = null;
            if (_unloadPreview?.previewToken == previewToken) _unloadPreview = null;
        }

        public static string GetPreview(string previewToken)
        {
            try
            {
                if (_preview != null && _preview.previewToken == previewToken) return JsonUtility.ToJson(_preview);
                if (_unloadPreview != null && _unloadPreview.previewToken == previewToken) return JsonUtility.ToJson(_unloadPreview);
                return JsonUtility.ToJson(EmberProjectOperationJournal.Read(Root, previewToken, true)
                    ?? new EmberOperationResult { status = "not_found", previewToken = previewToken });
            }
            catch (Exception error) { return Failure(error); }
        }

        public static string Preview(string requestJson)
        {
            try
            {
                var request = Parse(requestJson);
                if (request.action == "unload") throw new InvalidOperationException("请通过 BeginPreview 预览卸载。");
                using var progress = request.action == "load" || request.action == "scene_restore"
                    ? EmberTemplateLoadProgress.Begin(request.targetIds[0], restore: request.action == "scene_restore") : null;
                var result = Build(request).Result;
                result.previewToken = Guid.NewGuid().ToString("N"); result.requestJson = JsonUtility.ToJson(request);
                EmberProjectOperationJournal.Write(Root, result, true);
                return JsonUtility.ToJson(result);
            }
            catch (Exception error) { return Failure(error); }
        }
        public static string Apply(string requestJson)
        {
            try
            {
                string requested = DateTime.UtcNow.ToString("o");
                var request = Parse(requestJson);
                if (!Guid.TryParseExact(request.operationId, "N", out _)) throw new ArgumentException("operationId 必须为 N 格式 GUID。");
                var existing = EmberProjectOperationJournal.Read(Root, request.operationId);
                string key = RequestKey(request);
                if (existing != null)
                {
                    if (existing.requestFingerprint != key) throw new InvalidOperationException("operation_id_conflict:同 ID 参数不同。");
                    return GetOperation(request.operationId);
                }
                if (_preview != null) throw new InvalidOperationException("请等待分帧预览结束。");
                bool restore = request.action == "scene_restore";
                using var progress = restore ? EmberTemplateLoadProgress.Begin(request.targetIds[0], restore: true) : null;
                if (restore) EmberTemplateLoadProgress.Report("核对恢复预览与授权");
                bool unload = request.action == "unload";
                var preview = (unload ? _unloadPreview : EmberProjectOperationJournal.Read(Root, request.previewToken, true))
                    ?? throw new InvalidOperationException("预览不存在，请重新预览。");
                if (unload)
                {
                    if (request.previewToken != preview.previewToken) throw new InvalidOperationException("卸载预览已失效。");
                    if (preview.status != "preview") return JsonUtility.ToJson(preview);
                    _unloadPreview = null;
                }
                var original = Parse(preview.requestJson);
                original.authorization = request.authorization;
                if (RequestKey(original) != key) throw new InvalidOperationException("预览参数不匹配。");
                // 受理时只绑定已授权的预览，耗时复核由排队任务在操作场景前完成。
                bool deferred = request.action == "load" || restore || unload;
                var plan = deferred ? new Plan { Result = preview } : Build(request);
                var result = plan.Result;
                if (deferred)
                    result.events = new[] { new EmberOperationEvent { phase = "requested", atUTC = requested } };
                result.operationId = request.operationId; result.previewToken = request.previewToken;
                result.requestFingerprint = key; result.domainId = _domain; result.requestJson = JsonUtility.ToJson(request);
                if (!deferred && result.inputFingerprint != preview.inputFingerprint) { result.status = "stale_preview"; EmberProjectOperationJournal.Write(Root, result); return JsonUtility.ToJson(result); }
                CheckAuthorization(request, plan);
                if (result.blockers.Length > 0 || result.status == "no_change") { EmberProjectOperationJournal.Write(Root, result); return JsonUtility.ToJson(result); }
                if (restore) EmberTemplateLoadProgress.Report("检查项目操作占用");
                EnsureNoInterruptedWrites(restore ? request.parameters.parentOperationId : null);
                if (request.action == "scene_restore")
                {
                    var parent = EmberProjectOperationJournal.Read(Root, request.parameters.parentOperationId);
                    if (parent == null || parent.action != "load" || !parent.targetIds.SequenceEqual(request.targetIds)
                        || !EmberProjectLoadSceneLifecycle.Pending(parent)
                        || parent.status == "recovery_required" || parent.status == "interrupted_unknown")
                        throw new InvalidOperationException("原加载操作无法恢复场景，请重新预览。");
                    if (!string.IsNullOrEmpty(parent.sceneRestoreOperationId))
                    {
                        var child = EmberProjectOperationJournal.Read(Root, parent.sceneRestoreOperationId);
                        if (child != null && new[] { "accepted", "validating", "preparing", "interrupted_unknown" }.Contains(child.status))
                            throw new InvalidOperationException("原scene_restore尚未解决，先查原child ID。");
                    }
                    parent.sceneRestoreOperationId = request.operationId; EmberProjectOperationJournal.Write(Root, parent);
                    EmberProjectOperationGate.TransferToSceneRestore(parent.operationId, request.operationId);
                }
                else EmberProjectOperationGate.Reserve(request.operationId);
                try { EmberProjectOperationJournal.Phase(result, "accepted"); }
                catch { EmberProjectOperationGate.Release(request.operationId); throw; }
                _scheduled.Add(request.operationId);
                Schedule(() => Execute(request, result));
                return JsonUtility.ToJson(result);
            }
            catch (Exception error) { return Failure(error); }
        }
        public static string GetOperation(string operationId)
        {
            try
            {
                var result = EmberProjectOperationJournal.Read(Root, operationId);
                if (result == null) return JsonUtility.ToJson(new EmberOperationResult { operationId = operationId, status = "not_found" });
                EmberTemplateLoadProgress.Observe(result);
                if (new[] { "accepted", "validating", "preparing", "committing", "downloading" }.Contains(result.status)
                    && (result.domainId != _domain || result.status != "downloading" && !_scheduled.Contains(operationId)))
                {
                    result.recoveryPaths = Recoveries();
                    // preparing 的持久化早于任何停车、恢复场景或文件写入。
                    bool restore = result.action == "scene_restore" && result.sceneStatus == "restore_planned";
                    if ((restore || result.action == "load" && result.sceneStatus == "planned")
                        && result.status == "validating" && result.domainId != _domain
                        && !result.filesCommitted && string.IsNullOrEmpty(result.parkingHandle)
                        && result.recoveryPaths.Length == 0 && result.events.Select(e => e.phase)
                            .SequenceEqual(new[] { "requested", "accepted", "validating" }))
                    {
                        var parent = restore ? EmberProjectOperationJournal.Read(Root, result.parentOperationId) : null;
                        if (restore && (parent?.sceneRestoreOperationId != operationId || !EmberProjectLoadSceneLifecycle.Pending(parent)))
                            throw new InvalidOperationException("恢复场景的父子操作归属无法确认。");
                        result.message = "复核期间脚本重载，尚未执行本次操作。请重新预览。";
                        EmberProjectOperationJournal.Phase(result, "stale_preview");
                        _scheduled.Remove(operationId);
                        EmberProjectOperationGate.Release(operationId);
                        if (restore) EmberProjectOperationGate.Reserve(parent.operationId);
                        return JsonUtility.ToJson(result);
                    }
                    EmberProjectOperationJournal.Phase(result, "interrupted_unknown");
                    _scheduled.Remove(operationId);
                    // 未知写入不能释放占用、自动恢复或重新执行。
                    EmberProjectOperationGate.Reserve(operationId);
                }
                if (result.filesCommitted && result.domainId != _domain && result.status == "committed")
                    EmberProjectOperationJournal.Phase(result, result.compileStatus == "pending_verification" ? "awaiting_compile" : result.importStatus == "pending" ? "awaiting_import"
                        : result.cleanupStatus == "pending" ? "committed_cleanup_pending" : "completed");
                if (result.filesCommitted && result.status != "recovery_required" && result.status != "interrupted_unknown"
                    && !EmberProjectLoadSceneLifecycle.Pending(result) && !EmberUnloadJournal.Pending(result))
                    EmberProjectOperationGate.Release(operationId);
                if (result.status == "awaiting_import" && !EditorApplication.isUpdating && !EditorApplication.isCompiling)
                {
                    result.importStatus = "idle_observed";
                    EmberProjectOperationJournal.Phase(result, result.cleanupStatus == "pending" ? "committed_cleanup_pending" : "completed");
                }
                if (result.action == "unload" && result.status == "committed_postprocess_failed")
                {
                    ObserveUnloadRecovery(result);
                    return JsonUtility.ToJson(result);
                }
                bool retryImport = result.status == "committed_postprocess_failed" && result.filesCommitted
                    && result.action == "load" && !string.IsNullOrEmpty(result.parkingHandle)
                    && (result.sceneStatus == "awaiting_import_compile" || result.sceneStatus == "blocked_by_compile")
                    && result.events.Any(e => e.phase == "committed");
                // 仅允许已有停车现场的 Load 继续观察失败之后的新一轮编译，保留原异常和场景门禁。
                if (result.status == "awaiting_compile" || result.status == "importing" || retryImport)
                {
                    if (!retryImport)
                    {
                        result.message = "等待客户端主动编译并核 start/finish/reload/MVID/Console；查询不宣称验证通过。";
                        if (!EditorApplication.isUpdating) result.importStatus = "idle_observed";
                    }
                    var evidence = TestRoot == null ? null : CompileForTest;
                    DateTime.TryParse(SessionState.GetString("Ember.Operations.CompileStart", ""), out var start);
                    DateTime.TryParse(SessionState.GetString("Ember.Operations.CompileFinish", ""), out var finish);
                    DateTime.TryParse(SessionState.GetString("Ember.Operations.BeforeReload", ""), out var reload);
                    if (evidence.HasValue) (start, finish, reload) = evidence.Value;
                    if (result.domainId != _domain && !EditorApplication.isCompiling && !EditorApplication.isUpdating
                        && start != default
                        && DateTime.TryParse(result.events.Last(e => e.phase == (retryImport ? "committed_postprocess_failed" : "committed")).atUTC, out var committed)
                        && start >= committed && finish >= start && reload >= finish)
                    {
                        result.importStatus = "idle_observed";
                        result.compileStatus = !evidence.HasValue && SessionState.GetBool("Ember.Operations.CompileError", false) ? "failed" : "completed_observed";
                        result.message = "编译事件及新 domain 已观察；客户端仍须按项目规范核本轮 MVID 与 Console。";
                        if (EmberProjectLoadSceneLifecycle.Pending(result)) result.sceneStatus = result.compileStatus == "failed" ? "blocked_by_compile" : "awaiting_scene_restore";
                        EmberProjectOperationJournal.Phase(result, result.compileStatus == "failed" ? "committed_postprocess_failed"
                            : EmberProjectLoadSceneLifecycle.Pending(result) ? "awaiting_scene_restore"
                            : result.cleanupStatus == "pending" ? "committed_cleanup_pending" : "completed");
                        if (result.action == "unload" && result.status == "completed") EmberProjectOperationGate.Release(operationId);
                    }
                }
                return JsonUtility.ToJson(result);
            }
            catch (Exception error) { return Failure(error); }
        }

        private static void ObserveUnloadRecovery(EmberOperationResult result)
        {
            if (TestRoot != null || EditorApplication.isUpdating || EditorApplication.isCompiling ||
                EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer) return;
            DateTime.TryParse(SessionState.GetString("Ember.Operations.CompileStart", ""), out var start);
            DateTime.TryParse(SessionState.GetString("Ember.Operations.CompileFinish", ""), out var finish);
            DateTime.TryParse(SessionState.GetString("Ember.Operations.BeforeReload", ""), out var reload);
            if (!EmberUnloadJournal.CanRecheck(result, _domain, start, finish, reload,
                SessionState.GetBool("Ember.Operations.CompileError", true))) return;
            try
            {
                if (!IsSource() || !EmberTemplateUnload.EmptySource || Recoveries().Length != 0 ||
                    EmberSceneModeService.Declared || EditorBuildSettings.globalScenes.Any(s => EmberSceneMigration.ManagedScene(s.path)))
                    throw new IOException("工程、编辑身份、恢复目录或场景登记无法确认。");
                EmberUnloadJournal.VerifyCommitted(result, new HashSet<string>(AssetDatabase.GetAllAssetPaths(), StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception error)
            {
                result.message += "\n卸载后处理复核未通过 " + error.Message;
                return;
            }
            result.importStatus = "idle_observed";
            result.compileStatus = "completed_observed";
            result.message += "\n已核验原卸载后像及失败后的编译重载，仍需核对 Console。";
            EmberProjectOperationJournal.Phase(result, "completed");
            EmberProjectOperationGate.Release(result.operationId);
        }
        #endregion
    }
}
