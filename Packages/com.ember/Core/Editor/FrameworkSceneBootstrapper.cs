using System.Linq;
using UnityEngine;
using System;

using System.IO;
using System.Reflection;
using Ember.Basic;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Ember.Core.Editor
{
    /// <summary>
    /// 自动同步 Build Settings 场景列表。
    /// - 解析出的项目入口始终在首位（启动场景）
    /// - Assets/Game/Scenes/ 下所有 .unity 文件自动加入 Build Settings
    /// - 触发时机：编译完成 / 域重载 / Scenes 文件夹文件变更
    /// </summary>
    [InitializeOnLoad]
    public static class FrameworkSceneBootstrapper
    {
        private const string TAG = LogTags.CoreEditor;


        private const string SavedScenesKey = "Ember.FrameworkBootstrapper.SavedScenes.v2";

        static FrameworkSceneBootstrapper()
        {
            EditorApplication.delayCall += SyncBuildScenes;
            // 等待其他 InitializeOnLoad Guard 完成订阅，不依赖窗口重绘。
            EditorApplication.update += Subscribe;
            if (SessionState.GetString(SavedScenesKey, "") != "") WatchRestore();
        }

        private static void Subscribe()
        {
            EditorApplication.update -= Subscribe;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        // 后置 Guard 取消 Play 时可能没有 EnteredEditMode，且 delayCall 可持续挂起。
        private static void WatchRestore()
        {
            EditorApplication.update -= RestoreWhenIdle;
            EditorApplication.update += RestoreWhenIdle;
        }

        /// <summary>
        /// 进入 Play Mode 前：保存并关闭多余场景。
        /// 退出 Play Mode 后：恢复之前打开的场景。
        /// </summary>
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            switch (state)
            {
                case PlayModeStateChange.ExitingEditMode:
                    SaveAndCleanScenes();
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    RestoreWhenIdle();
                    break;
            }
        }

        private static void SaveAndCleanScenes()
        {
            // 如果其他 Guard（如 PlayModePageDefGuard）已阻止进入 Play，跳过清理
            if (!EditorApplication.isPlayingOrWillChangePlaymode) return;

            try
            {
                if (IsTestRunActive())
                {
                    PrepareTestStartup();
                    return;
                }

                if (!string.IsNullOrEmpty(SessionState.GetString(SavedScenesKey, "")))
                    throw new InvalidOperationException("尚有待恢复布局。");
                if (EmberTemplateUnload.EmptySource) throw new InvalidOperationException("请先在项目中心加载模板再试玩。");
                EmberScenePlayProof.Cancel();
                var before = EmberSceneModeService.Resolve();
                // 试玩自行管理场景布局，但正式启动器仍需要本次 Play 的证明。
                if (SessionState.GetBool("Ember.LevelAuthoring.OwnsSceneRestore", false))
                {
                    before.Check();
                    if (before.State != SceneModeState.Ready) return;
                    var trialStart = EditorSceneManager.playModeStartScene;
                    var entry = trialStart ? AssetDatabase.GetAssetPath(trialStart) : EditorSceneManager.GetSceneAt(0).path;
                    if (entry != before.Required[0] || Dirty())
                        throw new InvalidOperationException("试玩启动场景冲突或存在未保存的场景：" + entry);
                    EmberBuildSceneRegistry.CheckContent(entry);
                    WatchRestore();
                    EmberScenePlayProof.Arm(before.Signature);
                    return;
                }
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    EditorApplication.isPlaying = false;
                    return;
                }
                var path = EmberBuildSceneRegistry.ResolveBootstrap();
                var saved = EmberSceneModeService.Resolve();
                saved.Check();
                if (before.Signature != saved.Signature) throw new InvalidOperationException("保存后场景配置变化，请重新运行");
                if (saved.State == SceneModeState.Ready)
                {
                    var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
                    if (profile && profile.overrideGlobalScenes)
                        EmberSceneModeService.ValidateRows(saved,profile.scenes,profile.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray());
                    else EmberBuildSceneRegistry.Synchronize();
                    saved = EmberSceneModeService.Resolve();
                    saved.Check();
                }
                if (EmberBuildSceneRegistry.Guarded)
                    EmberBuildSceneRegistry.ValidateActualScenes(EmberBuildSceneRegistry.GetEffectiveScenes()
                        .Where(s => s.enabled).Select(s => s.path).ToArray());
                var start = EditorSceneManager.playModeStartScene;
                if (start && AssetDatabase.GetAssetPath(start) != path)
                    throw new InvalidOperationException("playModeStartScene 冲突：" + path);
                EmberBuildSceneRegistry.CheckContent(path);
                var snapshot = Capture();
                if (snapshot.items.Any(i => string.IsNullOrEmpty(i.guid)) || Dirty())
                    throw new InvalidOperationException("请先保存全部场景。");
                SessionState.SetString(SavedScenesKey, JsonUtility.ToJson(snapshot));
                WatchRestore();
                var opened = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (opened != EditorSceneManager.GetActiveScene() || opened.path != path)
                    throw new InvalidOperationException("启动场景切换失败：" + path);
                EmberBuildSceneRegistry.CheckContent(path);
                EmberScenePlayProof.Arm(saved.Signature);
            }
            catch (Exception error)
            {
                EditorApplication.isPlaying = false;
                EmberDebug.LogError(TAG, error.ToString());
            }
        }

        // Test Runner 管理场景布局。只有使用正式入口的测试才需要本次 Play 的证明。
        private static void PrepareTestStartup()
        {
            EmberScenePlayProof.Cancel();
            if (!EmberSceneModeService.Declared || EmberTemplateUnload.EmptySource) return;
            var start = EditorSceneManager.playModeStartScene;
            var entry = start ? AssetDatabase.GetAssetPath(start) : EditorSceneManager.GetSceneAt(0).path;
            if (string.IsNullOrEmpty(entry) ||
                entry != AssetDatabase.GUIDToAssetPath(EmberBuildSceneDeclarations.instance.modeStartup)) return;

            var mode = EmberSceneModeService.Resolve();
            mode.Check();
            if (mode.State != SceneModeState.Ready) return;
            EmberBuildSceneRegistry.CheckContent(entry);
            EmberScenePlayProof.Arm(mode.Signature);
        }

        [Serializable] private class Item { public string guid; public bool active, loaded; }
        [Serializable] private class Layout { public Item[] items; }
        private static Layout Capture() => new Layout
        {
            items = EditorSceneManager.GetSceneManagerSetup().Select(s => new Item
            {
                guid = AssetDatabase.AssetPathToGUID(s.path), active = s.isActive, loaded = s.isLoaded
            }).ToArray()
        };

        private static bool Dirty() => Enumerable.Range(0, EditorSceneManager.sceneCount)
            .Any(i => EditorSceneManager.GetSceneAt(i).isDirty);

        [MenuItem("Ember/恢复启动前布局")]
        private static void RestoreWhenIdle()
        {
            // 请求停止后 will 可先于 isPlaying 变为 false。保留 update，直到真正回到编辑态。
            if (restoring || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating ||
                SessionState.GetBool("Ember.LevelAuthoring.OwnsSceneRestore", false) || IsTestRunActive()) return;
            EditorApplication.update -= RestoreWhenIdle;
            EmberScenePlayProof.Cancel();
            var json = SessionState.GetString(SavedScenesKey, "");
            if (json == "") return;
            restoring = true;
            try { RestoreLayout(json); }
            finally { restoring = false; }
        }

        private static bool restoring;
        private static void RestoreLayout(string json)
        {
            var setup = JsonUtility.FromJson<Layout>(json).items.Select(i => new SceneSetup
            {
                path = AssetDatabase.GUIDToAssetPath(i.guid), isActive = i.active, isLoaded = i.loaded
            }).ToArray();
            if (!Dirty() && setup.All(s => File.Exists(s.path)))
            {
                if (json != JsonUtility.ToJson(Capture())) EditorSceneManager.RestoreSceneManagerSetup(setup);
                if (json == JsonUtility.ToJson(Capture()))
                {
                    SessionState.EraseString(SavedScenesKey);
                    return;
                }
            }
            EmberDebug.LogWarning(TAG, "场景缺失、未保存或布局不同，请修复后执行 Ember/恢复启动前布局。");
        }

        private static bool IsTestRunActive()
        {
#if UNITY_INCLUDE_TESTS
            try
            {
                Type apiType = null;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    apiType = assembly.GetType("UnityEditor.TestTools.TestRunner.Api.TestRunnerApi", false);
                    if (apiType != null) break;
                }
                if (apiType == null) return false;

                var isRunActive = apiType.GetMethod("IsRunActive", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return isRunActive != null && isRunActive.Invoke(null, null) is bool active && active;
            }
            catch
            {
                // 测试框架内部结构变化时不能阻断正常进入 Play；按非测试处理。
            }
#endif
            return false;
        }

        private class ScenesAssetPostprocessor : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(
                string[] imported, string[] deleted, string[] movedFrom, string[] movedTo)
            {
                if (!imported.Concat(deleted).Concat(movedFrom).Concat(movedTo).Any(IsInScenesFolder)) return;
                EditorApplication.delayCall -= SyncBuildScenes;
                EditorApplication.delayCall += SyncBuildScenes;
            }

            private static bool IsInScenesFolder(string path) =>
                path.StartsWith("Assets/") && path.EndsWith(".unity");
        }

        /// <summary>
        /// 扫描 Scenes 文件夹，同步到 EditorBuildSettings。
        /// FrameworkScene 强制首位，其余按文件名排序。
        /// </summary>
        public static void Synchronize() => EmberBuildSceneRegistry.Synchronize();

        private static void SyncBuildScenes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || IsTestRunActive() || EmberTemplateUnload.EmptySource) return;
            try { Synchronize(); }
            catch (Exception error) { EmberDebug.LogWarning(TAG, error.Message); }
        }
    }
}
