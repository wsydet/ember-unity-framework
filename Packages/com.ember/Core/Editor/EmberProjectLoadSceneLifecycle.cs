// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.Core.Editor
{
    /// <summary>Load的内存scene停车和具名恢复；不保存scene，不复制业务或重放文件Load。</summary>
    [InitializeOnLoad]
    internal static class EmberProjectLoadSceneLifecycle
    {
        #region 内部参数
        private const string SESSION = "Ember.LoadScenes.Session", EPOCH = "Ember.LoadScenes.Epoch";
        [Serializable] private sealed class Scenes { public EmberOperationScene[] scenes; public string prefab; }
        internal static string Session => SessionState.GetString(SESSION, "");
        internal static int Epoch => SessionState.GetInt(EPOCH, 0);
        internal static string TestManagedPrefix, TestTemplateAssets;
        internal static Action<int> BeforeCloseForTest;
        internal static Action BeforeRestoreForTest;
        #endregion

        #region 生命周期
        static EmberProjectLoadSceneLifecycle()
        {
            if (string.IsNullOrEmpty(Session)) SessionState.SetString(SESSION, Guid.NewGuid().ToString("N"));
            EditorSceneManager.sceneOpened += (_, __) => Changed();
            EditorSceneManager.sceneClosed += _ => Changed();
            EditorSceneManager.newSceneCreated += (_, __, ___) => Changed();
            EditorSceneManager.sceneDirtied += _ => Changed();
            EditorSceneManager.activeSceneChangedInEditMode += (_, __) => Changed();
        }
        #endregion

        #region 内部方法
        private static void Changed() => SessionState.SetInt(EPOCH, unchecked(Epoch + 1));
        internal static string Handle(Scene scene)
        {
#if UNITY_6000_5_OR_NEWER
            return scene.handle.GetRawData().ToString(CultureInfo.InvariantCulture);
#else
            return scene.handle.ToString(CultureInfo.InvariantCulture);
#endif
        }
        private static bool Managed(string path) => TestManagedPrefix != null && path.StartsWith(TestManagedPrefix, StringComparison.Ordinal)
            || EmberProjectSetup.BusinessDirectories.Any(p => path.StartsWith("Assets/" + p + "/", StringComparison.Ordinal));
        private static string Raw(string path) => string.Join("\n", EmberTemplateRawTree.Capture(path).Nodes.Select(p => p.Key + "\t" + p.Value));
        private static string ProjectPath(string root, string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(".unity", StringComparison.Ordinal)
                || path.Contains('\\') || path.Contains("..")) throw new InvalidOperationException("scene路径必须是工程内规范Assets相对.unity路径。");
            string full = Path.GetFullPath(Path.Combine(root, path));
            if (!full.StartsWith(Path.Combine(root, "Assets") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("scene越出Assets。");
            return full;
        }
        private static EmberOperationScene FileScene(string root, string path, string source, bool loaded, bool active)
        {
            ProjectPath(root, path);
            return new EmberOperationScene { path = path, loaded = loaded, active = active, valid = File.Exists(source),
                raw = Raw(source), meta = Raw(source + ".meta"),
                guid = File.Exists(source + ".meta") ? Regex.Match(File.ReadAllText(source + ".meta"), @"(?m)^guid:\s*([a-fA-F0-9]{32})").Groups[1].Value : "" };
        }
        private static void Event(EmberOperationResult result, string phase)
        {
            result.events = result.events.Concat(new[] { new EmberOperationEvent { phase = phase, atUTC = DateTime.UtcNow.ToString("o") } }).ToArray();
            EmberProjectOperationJournal.Write(result.projectRoot, result);
        }
        private static Scene Find(string handle)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            { var scene = SceneManager.GetSceneAt(i); if (Handle(scene) == handle) return scene; }
            return default;
        }
        private static void CheckTargetSetup(EmberOperationScene[] scenes)
        {
            if (scenes == null || scenes.Length == 0 || !scenes.Any(s => s.loaded) || scenes.Count(s => s.active) != 1 || scenes.Any(s => s.active && !s.loaded)
                || scenes.Select(s => s.path).Distinct(StringComparer.Ordinal).Count() != scenes.Length)
                throw new InvalidOperationException("目标SceneSetup须有唯一active、至少一个loaded且路径不重复。");
        }
        private static bool SameSetup(EmberOperationScene[] first, EmberOperationScene[] second) =>
            first.Select(s => s.path + "\t" + s.loaded + "\t" + s.active).SequenceEqual(second.Select(s => s.path + "\t" + s.loaded + "\t" + s.active));
        #endregion

        #region 外部方法
        internal static string PrefabPath => PrefabStageUtility.GetCurrentPrefabStage()?.assetPath;
        internal static EmberOperationScene[] Capture(string root)
        {
            var active = SceneManager.GetActiveScene();
            var result = new List<EmberOperationScene>();
            foreach (var setup in EditorSceneManager.GetSceneManagerSetup())
            {
                var scene = SceneManager.GetSceneByPath(setup.path);
                var item = string.IsNullOrEmpty(setup.path) ? new EmberOperationScene { path = "" }
                    : FileScene(root, setup.path, ProjectPath(root, setup.path), setup.isLoaded, setup.isActive);
                item.loaded = setup.isLoaded; item.active = setup.isActive;
                item.handle = scene.IsValid() ? Handle(scene) : "";
                item.valid = scene.IsValid(); item.dirty = scene.IsValid() && scene.isDirty;
                result.Add(item);
            }
            // Untitled不能用GetSceneByPath可靠识别；按native集合补齐并保留真实handle。
            result.RemoveAll(s => string.IsNullOrEmpty(s.path));
            foreach (int index in Enumerable.Range(0, SceneManager.sceneCount))
            {
                var scene = SceneManager.GetSceneAt(index);
                if (!string.IsNullOrEmpty(scene.path)) continue;
                result.Add(new EmberOperationScene { path = "", handle = Handle(scene), loaded = scene.isLoaded,
                    active = scene == active, valid = scene.IsValid(), dirty = scene.isDirty });
            }
            return result.ToArray();
        }
        internal static string Context(string root) => JsonUtility.ToJson(new Scenes { scenes = Capture(root), prefab = PrefabPath });
        internal static string Intent(EmberOperationResult result) => JsonUtility.ToJson(new Scenes { scenes = result.scenePlan, prefab = result.prefabPath })
            + JsonUtility.ToJson(new Scenes { scenes = result.targetScenes });
        internal static string[] BusinessPaths(string root)
        {
            return EmberProjectSetup.BusinessDirectories.Select(p => Path.Combine(root, "Assets", p))
                .Concat(EmberProjectSetup.BusinessDirectories.Select(p => Path.Combine(root, "Assets", p) + ".meta"))
                .Concat(new[] { Path.Combine(root, "Assets/Ember.meta"), Path.Combine(root, "Assets/Editor/EmberEditingTemplate.json"),
                    Path.Combine(root, "Assets/Editor/EmberDeployedTemplates.json"), Path.Combine(root, ".agents/ember-ai-skills.json"),
                    Path.Combine(root, ".agents/skills"), Path.Combine(root, EmberExtensionProject.ConfigurationPath) }).ToArray();
        }

        internal static string BusinessState(string root, Dictionary<string, string> snapshot = null)
        {
            var paths = BusinessPaths(root);
            snapshot ??= new EmberOperationInputScan(paths).Read();
            return EmberProjectOperationJournal.Digest(string.Join("\n", paths.Select(p => p + "\n" + snapshot[p])));
        }
        internal static void PlanLoad(EmberOperationRequest request, EmberOperationResult result, List<string> blockers, List<EmberOperationDifference> changes)
        {
            result.sceneSession = Session; result.sceneEpoch = Epoch; result.scenePlan = Capture(result.projectRoot); result.prefabPath = PrefabPath;
            if (result.prefabPath != null) blockers.Add("scene_prefab_stage_open:首版Load须先具名退出PrefabStage。");
            if (result.scenePlan.Any(s => string.IsNullOrEmpty(s.path) && !UnloadPlaceholder(s)))
                blockers.Add("scene_untitled_open:请先保护未命名场景。无模板时可在模板开发页明确指定唯一干净、零根的空场景。");
            if (result.scenePlan.Any(s => s.dirty)) blockers.Add("scene_dirty");
            var requested = request.parameters.scenePolicy == "restore_existing_paths" ? result.scenePlan : request.parameters.sceneSetup;
            if (request.parameters.scenePolicy != "restore_existing_paths" && request.parameters.scenePolicy != "open_target_setup") blockers.Add("unknown_scene_policy");
            if (request.parameters.scenePolicy == "restore_existing_paths" && result.scenePlan.Length == 1 && UnloadPlaceholder(result.scenePlan[0]))
                requested = new[] { new EmberOperationScene { path = EmberBuildSceneRegistry.DefaultPath, loaded = true, active = true } };
            if (requested == null || requested.Length == 0) { blockers.Add("scene_target_required"); result.targetScenes = Array.Empty<EmberOperationScene>(); return; }
            var targets = new List<EmberOperationScene>();
            foreach (var scene in requested)
            {
                if (string.IsNullOrEmpty(scene.path)) continue;
                string source = Managed(scene.path) ? Path.Combine(TestTemplateAssets ?? EmberProjectSetup.GetTemplateAssetsPath(request.targetIds[0]), scene.path.Substring(7)) : ProjectPath(result.projectRoot, scene.path);
                var target = FileScene(result.projectRoot, scene.path, source, scene.loaded, scene.active);
                if (!target.valid || string.IsNullOrEmpty(target.guid)) blockers.Add("scene_target_required:" + scene.path);
                targets.Add(target);
            }
            result.targetScenes = targets.ToArray();
            try { CheckTargetSetup(result.targetScenes); } catch (Exception error) { blockers.Add(error.Message); }
            foreach (string path in result.scenePlan.Select(s => s.path).Concat(result.targetScenes.Select(s => s.path)).Where(p => !string.IsNullOrEmpty(p)).Distinct())
                changes.Add(new EmberOperationDifference { path = path, kind = "scene_park_restore:对象引用/Selection/Undo瞬态上下文不保证恢复" });
            result.sceneStatus = "planned";
        }
        internal static bool EligibleEmpty(EmberOperationScene item, int count, int roots, string credential) =>
            count == 1 && roots == 0 && item != null && item.valid && item.loaded && item.active && !item.dirty &&
            string.IsNullOrEmpty(item.path) && !string.IsNullOrEmpty(item.handle) && item.handle == credential;

        internal static string EmptyCandidate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                PrefabPath != null || SceneManager.sceneCount != 1 || !EmberTemplateUnload.EmptySource) return null;
            var scene = SceneManager.GetActiveScene();
            return scene.IsValid() && scene.isLoaded && string.IsNullOrEmpty(scene.path) && !scene.isDirty &&
                scene.rootCount == 0 ? Handle(scene) : null;
        }

        private static bool UnloadPlaceholder(EmberOperationScene item)
        {
            return EligibleEmpty(item, SceneManager.sceneCount, 0, SessionState.GetString(EmberTemplateUnload.EMPTY_HANDLE, ""))
                && item.handle == EmptyCandidate();
        }

        internal static void Park(EmberOperationResult result)
        {
            if (Session != result.sceneSession || Epoch != result.sceneEpoch || PrefabPath != null || result.scenePlan.Any(s => s.dirty || string.IsNullOrEmpty(s.path) && !UnloadPlaceholder(s))
                || Context(result.projectRoot) != JsonUtility.ToJson(new Scenes { scenes = result.scenePlan, prefab = result.prefabPath }))
                throw new InvalidOperationException("stale_preview:停车前scene上下文变化。");
            result.sceneStatus = "parking"; result.closedScenes = Array.Empty<string>(); Event(result, "scene_parking_started");
            bool reuse = result.scenePlan.Length == 1 && UnloadPlaceholder(result.scenePlan[0]);
            var parking = reuse ? SceneManager.GetActiveScene() :
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            result.parkingHandle = Handle(parking); SessionState.SetString("Ember.LoadScenes.Owner." + result.operationId, result.parkingHandle);
            Event(result, reuse ? "scene_parking_reused" : "scene_parking_created");
            int closeIndex = 0;
            foreach (var item in reuse ? Array.Empty<EmberOperationScene>() : result.scenePlan)
            {
                BeforeCloseForTest?.Invoke(closeIndex++);
                var scene = Find(item.handle);
                if (!scene.IsValid() || scene.path != item.path || scene.isDirty || Raw(ProjectPath(result.projectRoot, item.path)) != item.raw
                    || Raw(ProjectPath(result.projectRoot, item.path) + ".meta") != item.meta || PrefabPath != null)
                    throw new InvalidOperationException("scene_prepare_failed:关闭前场景变化：" + item.path);
                if (!EditorSceneManager.CloseScene(scene, true)) throw new InvalidOperationException("scene_prepare_failed:CloseScene返回false：" + item.path);
                result.closedScenes = result.closedScenes.Concat(new[] { item.path }).ToArray(); Event(result, "scene_closed:" + item.path);
            }
            result.parkedContext = Context(result.projectRoot); result.parkedEpoch = Epoch; result.sceneStatus = "parked";
            ValidateParked(result); Event(result, "scene_parked");
        }
        internal static void ValidateParked(EmberOperationResult result)
        {
            var scene = Find(result.parkingHandle);
            if (Session != result.sceneSession || SessionState.GetString("Ember.LoadScenes.Owner." + result.operationId, "") != result.parkingHandle
                || SceneManager.sceneCount != 1 || !scene.IsValid() || !string.IsNullOrEmpty(scene.path) || scene.isDirty || scene.rootCount != 0
                || PrefabPath != null || Epoch != result.parkedEpoch || Context(result.projectRoot) != result.parkedContext)
                throw new InvalidOperationException("scene_context_changed:停车归属/现场不可证，保留当前内容。");
        }
        internal static bool UntouchedFailure(EmberOperationResult parent) =>
            parent.action == "load" && parent.status == "needs_decision" && parent.sceneStatus == "scene_prepare_failed" &&
            !parent.filesCommitted && string.IsNullOrEmpty(parent.parkingHandle) && string.IsNullOrEmpty(parent.parkedContext) &&
            parent.closedScenes?.Length == 0 && parent.backupPaths?.Length == 0 && parent.recoveryPaths?.Length == 0 &&
            parent.events.Select(e => e.phase).SequenceEqual(new[] { "requested", "accepted", "validating", "preparing",
                "scene_parking_started", "needs_decision" });

        private static bool ReturningEmpty(EmberOperationResult parent) =>
            !parent.filesCommitted && parent.targetScenes?.Length == 1 && string.IsNullOrEmpty(parent.targetScenes[0].path);

        private static void VerifyEmptyReturn(EmberOperationResult parent)
        {
            string owner = SessionState.GetString("Ember.LoadScenes.Owner." + parent.operationId, "");
            if (Session != parent.sceneSession || parent.scenePlan?.Length != 1 || !UnloadPlaceholder(parent.scenePlan[0])
                || !UnloadPlaceholder(parent.targetScenes[0]) || parent.closedScenes?.Length != 0
                || Context(parent.projectRoot) != parent.restoreContext)
                throw new InvalidOperationException("scene_context_changed:原空占位不可证");
            if (UntouchedFailure(parent) && owner == "") return;
            if (parent.parkingHandle != parent.scenePlan[0].handle || parent.status != "failed_rolled_back"
                && parent.sceneStatus != "scene_prepare_failed") throw new InvalidOperationException("scene_parking_unknown");
            ValidateParked(parent);
        }

        internal static void PlanRestore(EmberOperationResult parent, EmberOperationResult result, List<string> blockers, List<EmberOperationDifference> changes, string policy = "restore_parked", string businessState = null)
        {
            result.parentOperationId = parent.operationId; result.scenePlan = Capture(result.projectRoot); result.prefabPath = PrefabPath;
            result.sceneEpoch = Epoch;
            result.targetScenes = parent.targetScenes; result.sceneSession = Session;
            if (parent.filesCommitted && parent.compileStatus != "completed_observed") blockers.Add("scene_awaiting_compile:须主动编译并核本轮事件/新domain/MVID/Console。");
            if (!parent.filesCommitted && parent.status != "failed_rolled_back" && parent.sceneStatus != "scene_prepare_failed") blockers.Add("scene_blocked_by_file_recovery");
            if (parent.sceneStatus == "completed") { result.sceneStatus = "completed"; return; }
            if (PrefabPath != null || result.scenePlan.Any(s => s.dirty)) blockers.Add("scene_dirty_or_prefab");
            if (EmberProjectDirtyAssets.BlockingForSceneOnly()) blockers.Add("scene_author_content_dirty");
            try
            {
                if (policy == "confirm_existing_targets") ValidateExistingTargets(parent, false);
                else if (policy != "restore_parked") throw new InvalidOperationException("unknown_scene_restore_policy");
                else if (ReturningEmpty(parent)) VerifyEmptyReturn(parent);
                else if (parent.sceneStatus == "restore_failed" || parent.sceneStatus == "scene_prepare_failed")
                {
                    if (Session != parent.sceneSession || Context(result.projectRoot) != parent.restoreContext)
                        throw new InvalidOperationException("scene_context_changed");
                    if (result.scenePlan.Any(s => !parent.targetScenes.Any(t => !string.IsNullOrEmpty(s.path) && t.path == s.path)
                        && (s.handle != parent.parkingHandle || SessionState.GetString("Ember.LoadScenes.Owner." + parent.operationId, "") != s.handle)))
                        throw new InvalidOperationException("scene_new_content:恢复不得关闭后来增加的scene。");
                }
                else ValidateParked(parent);
                if ((businessState ?? BusinessState(result.projectRoot)) != parent.loadedBusinessFingerprint) blockers.Add("scene_business_changed");
                if (!ReturningEmpty(parent)) foreach (var scene in parent.targetScenes ?? Array.Empty<EmberOperationScene>())
                {
                    string path = ProjectPath(result.projectRoot, scene.path);
                    if (Raw(path) != scene.raw || Raw(path + ".meta") != scene.meta) blockers.Add("scene_target_changed:" + scene.path);
                }
            }
            catch (Exception error) { blockers.Add(error.Message); }
            result.sceneStatus = "restore_planned";
            changes.Add(new EmberOperationDifference { path = "@scene_restore:" + parent.operationId, kind = ReturningEmpty(parent)
                ? "confirm_unchanged_empty_scene" : policy == "confirm_existing_targets" ? "scene_confirm_existing_targets_only" : "scene_restore_only" });
        }

        private static void ValidateExistingTargets(EmberOperationResult parent, bool verifyBusiness = true)
        {
            if (parent.action != "load" || !parent.filesCommitted || parent.compileStatus != "completed_observed"
                || new[] { "interrupted_unknown", "recovery_required", "failed_rolled_back", "blocked_by_compile" }.Contains(parent.status))
                throw new InvalidOperationException("scene_confirm_parent_not_ready");
            if (Session != parent.sceneSession) throw new InvalidOperationException("scene_confirm_session_changed");
            if (Find(parent.parkingHandle).IsValid()) throw new InvalidOperationException("scene_confirm_parking_still_exists:使用默认恢复流程。");
            CheckTargetSetup(parent.targetScenes);
            var current = Capture(parent.projectRoot);
            if (PrefabPath != null || current.Any(s => s.dirty || !s.valid || string.IsNullOrEmpty(s.path)) || EmberProjectDirtyAssets.BlockingForSceneOnly())
                throw new InvalidOperationException("scene_confirm_author_content");
            if (!SameSetup(parent.targetScenes, current)) throw new InvalidOperationException("scene_confirm_setup_mismatch");
            if (current.Where((s, i) => s.raw != parent.targetScenes[i].raw || s.meta != parent.targetScenes[i].meta || s.guid != parent.targetScenes[i].guid).Any())
                throw new InvalidOperationException("scene_confirm_target_bytes_or_guid_changed");
            if (verifyBusiness && BusinessState(parent.projectRoot) != parent.loadedBusinessFingerprint) throw new InvalidOperationException("scene_business_changed");
        }

        /// <summary>显式确认精确目标已被外部恢复；不调用任何场景打开、关闭、排序、激活或保存API。</summary>
        internal static void ConfirmExistingTargets(EmberOperationResult parent)
        {
            EmberTemplateLoadProgress.Report("确认已恢复的场景与业务文件");
            ValidateExistingTargets(parent);
            parent.actualScenes = Capture(parent.projectRoot);
            parent.dirtyAfterOpen = Array.Empty<string>();
            parent.sceneStatus = "completed";
            SessionState.EraseString("Ember.LoadScenes.Owner." + parent.operationId);
            Event(parent, "scene_targets_confirmed_existing");
        }
        internal static void Restore(EmberOperationResult parent)
        {
            // 后台快照和本次 update 之间可能发生同长度、同时间戳的外部改写。
            // 保持停车状态，先同步复读所有原始业务字节，直到开场景都不再让出。
            EmberTemplateLoadProgress.Report("打开场景前同步复核业务原件 · MCP 可能暂停");
            if (BusinessState(parent.projectRoot) != parent.loadedBusinessFingerprint)
                throw new InvalidOperationException("scene_business_changed");
            if (ReturningEmpty(parent))
            {
                VerifyEmptyReturn(parent);
                parent.actualScenes = Capture(parent.projectRoot);
                parent.dirtyAfterOpen = Array.Empty<string>();
                parent.sceneStatus = "completed";
                SessionState.EraseString("Ember.LoadScenes.Owner." + parent.operationId);
                Event(parent, "scene_empty_confirmed");
                return;
            }
            parent.sceneStatus = "restoring"; Event(parent, "scene_restore_started");
            try
            {
                CheckTargetSetup(parent.targetScenes);
                BeforeRestoreForTest?.Invoke();
                int opened = 0;
                EmberTemplateLoadProgress.Report("恢复目标场景", opened, parent.targetScenes.Length);
                foreach (var target in parent.targetScenes.OrderByDescending(s => s.loaded))
                {
                    if (Capture(parent.projectRoot).Any(s => s.handle != parent.parkingHandle && !parent.targetScenes.Any(t => t.path == s.path)))
                        throw new InvalidOperationException("scene_new_content_during_open");
                    var scene = SceneManager.GetSceneByPath(target.path);
                    if (scene.IsValid() && scene.isLoaded != target.loaded) throw new InvalidOperationException("scene_partial_loaded_mismatch");
                    if (!scene.IsValid())
                    {
                        if (SceneManager.sceneCount == 1 && Find(parent.parkingHandle).IsValid())
                        {
                            ValidateParked(parent);
                            if (!target.loaded) throw new InvalidOperationException("scene_loaded_target_required");
                            EditorSceneManager.OpenScene(target.path, OpenSceneMode.Single);
                            if (SessionState.GetString(EmberTemplateUnload.EMPTY_HANDLE, "") == parent.parkingHandle)
                                SessionState.EraseString(EmberTemplateUnload.EMPTY_HANDLE);
                        }
                        else EditorSceneManager.OpenScene(target.path, target.loaded ? OpenSceneMode.Additive : OpenSceneMode.AdditiveWithoutLoading);
                    }
                    EmberTemplateLoadProgress.Report("恢复目标场景", ++opened, parent.targetScenes.Length);
                }
                EmberTemplateLoadProgress.Report("核对场景顺序、活动场景和停车现场");
                for (int i = parent.targetScenes.Length - 2; i >= 0; i--)
                    EditorSceneManager.MoveSceneBefore(SceneManager.GetSceneByPath(parent.targetScenes[i].path), SceneManager.GetSceneByPath(parent.targetScenes[i + 1].path));
                SceneManager.SetActiveScene(SceneManager.GetSceneByPath(parent.targetScenes.Single(s => s.active).path));
                var parking = Find(parent.parkingHandle);
                if (parking.IsValid())
                {
                    if (Session != parent.sceneSession || SessionState.GetString("Ember.LoadScenes.Owner." + parent.operationId, "") != parent.parkingHandle
                        || !string.IsNullOrEmpty(parking.path) || parking.isDirty || parking.rootCount != 0)
                    {
                        parent.sceneStatus = "scene_cleanup_pending"; parent.actualScenes = Capture(parent.projectRoot);
                        parent.restoreContext = Context(parent.projectRoot); Event(parent, "scene_cleanup_pending"); return;
                    }
                    if (!EditorSceneManager.CloseScene(parking, true)) throw new InvalidOperationException("scene_parking_cleanup_failed");
                }
                parent.actualScenes = Capture(parent.projectRoot);
                if (!SameSetup(parent.targetScenes, parent.actualScenes)) throw new InvalidOperationException("scene_target_setup_mismatch");
                if (parent.actualScenes.Where((s, i) => s.raw != parent.targetScenes[i].raw || s.meta != parent.targetScenes[i].meta).Any())
                    throw new InvalidOperationException("scene_target_bytes_changed_during_open");
                parent.dirtyAfterOpen = parent.actualScenes.Where(s => s.dirty).Select(s => s.path).ToArray();
                parent.sceneStatus = "completed"; SessionState.EraseString("Ember.LoadScenes.Owner." + parent.operationId);
                Event(parent, "scene_restore_completed");
            }
            catch
            {
                parent.actualScenes = Capture(parent.projectRoot); parent.restoreContext = Context(parent.projectRoot);
                parent.sceneStatus = "restore_failed"; Event(parent, "scene_restore_failed"); throw;
            }
        }
        internal static bool Pending(EmberOperationResult result) => result.action == "load"
            && result.sceneStatus != "not_required" && result.sceneStatus != "planned" && result.sceneStatus != "completed";
        #endregion
    }
}
