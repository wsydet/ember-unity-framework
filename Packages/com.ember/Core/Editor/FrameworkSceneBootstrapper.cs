using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Ember.Basic;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Ember.Core.Editor
{
    /// <summary>
    /// 自动同步 Build Settings 场景列表。
    /// - FrameworkScene 始终在首位（启动场景）
    /// - Assets/Game/Scenes/ 下所有 .unity 文件自动加入 Build Settings
    /// - 触发时机：编译完成 / 域重载 / Scenes 文件夹文件变更
    /// </summary>
    [InitializeOnLoad]
    public static class FrameworkSceneBootstrapper
    {
        private const string TAG = LogTags.CoreEditor;
        private const string ScenesFolder = "Assets/Game/Scenes";
        private const string FrameworkSceneName = "FrameworkScene";
        private const string ScenePath = "Assets/Game/Scenes/FrameworkScene.unity";

        private const string SavedScenesKey = "Ember.FrameworkBootstrapper.SavedScenes";

        static FrameworkSceneBootstrapper()
        {
            EditorApplication.delayCall += SyncBuildScenes;
            // 延迟订阅 playModeStateChanged，确保 PlayModePageDefGuard 等
            // 其他 [InitializeOnLoad] 的 Guard 先订阅、先执行。
            // 如果 Guard 阻止了 Play，SaveAndCleanScenes 就不会执行。
            EditorApplication.delayCall += () =>
            {
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
            };
        }

        /// <summary>
        /// 进入 Play Mode 前：保存并关闭多余场景。
        /// 退出 Play Mode 后：恢复之前打开的场景。
        /// </summary>
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (SessionState.GetBool("Ember.LevelAuthoring.OwnsSceneRestore", false)) return;
            switch (state)
            {
                case PlayModeStateChange.ExitingEditMode:
                    SaveAndCleanScenes();
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    RestoreScenes();
                    break;
            }
        }

        private static void SaveAndCleanScenes()
        {
            // 如果其他 Guard（如 PlayModePageDefGuard）已阻止进入 Play，跳过清理
            if (!EditorApplication.isPlayingOrWillChangePlaymode) return;

            // 测试运行器自己管理场景；此时弹出“保存场景”确认会让无人值守的测试永久停住。
            // 仅跳过测试运行期间的保存/清理，正常进入 Play 仍保留原生确认。
            if (IsTestRunActive()) return;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var frameworkPath = FindFrameworkScenePath();
            if (string.IsNullOrEmpty(frameworkPath)) return;

            // 保存并关闭除 FrameworkScene 外的所有场景
            var others = new List<string>();
            for (int i = EditorSceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (scene.path != frameworkPath)
                {
                    others.Add(scene.path);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
            var joined = string.Join("|", others);
            SessionState.SetString(SavedScenesKey, joined);
            EmberDebug.LogFlow(TAG, $"进入 Play Mode：已保存 {others.Count} 个场景并关闭。");
        }

        private static void RestoreScenes()
        {
            var joined = SessionState.GetString(SavedScenesKey, "");
            if (string.IsNullOrEmpty(joined)) return;

            SessionState.EraseString(SavedScenesKey);
            var paths = joined.Split('|');

            EditorApplication.delayCall += () =>
            {
                foreach (var path in paths)
                {
                    if (System.IO.File.Exists(path))
                        EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                }
                EmberDebug.LogFlow(TAG, $"退出 Play Mode：已恢复 {paths.Length} 个场景。");
            };
        }

        /// <summary>
        /// Unity Test Framework 没有公开的运行中查询；TestRunnerApi.IsRunActive 的语义正是
        /// “是否存在 isRunning 的测试作业”。通过反射读取，避免在测试程序集里维护易失的
        /// SessionState，也避免让正常 Play 误判。类型不可用时按非测试处理，保留原确认流程。
        /// </summary>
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

        private static string FindFrameworkScenePath()
        {
            if (System.IO.File.Exists(ScenePath)) return ScenePath;
            return null;
        }

        /// <summary>
        /// 当 Scenes 文件夹下有 .unity 文件变动时触发同步。
        /// </summary>
        private class ScenesAssetPostprocessor : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(
                string[] imported, string[] deleted, string[] movedFrom, string[] movedTo)
            {
                foreach (var path in imported)
                    if (IsInScenesFolder(path)) { SyncBuildScenes(); return; }

                foreach (var path in deleted)
                    if (IsInScenesFolder(path)) { SyncBuildScenes(); return; }

                foreach (var path in movedTo)
                    if (IsInScenesFolder(path)) { SyncBuildScenes(); return; }
            }

            private static bool IsInScenesFolder(string path) =>
                path.StartsWith("Assets/") && path.EndsWith(".unity");
        }

        /// <summary>
        /// 扫描 Scenes 文件夹，同步到 EditorBuildSettings。
        /// FrameworkScene 强制首位，其余按文件名排序。
        /// </summary>
        public static void Synchronize() => SyncBuildScenes();

        private static void SyncBuildScenes()
        {
            // 扫描文件夹下所有场景
            var allScenes = new List<string>();
            if (Directory.Exists(ScenesFolder))
            {
                foreach (var file in Directory.GetFiles(ScenesFolder, "*.unity", SearchOption.AllDirectories))
                {
                    allScenes.Add(file.Replace("\\", "/"));
                }
            }

            if (allScenes.Count == 0)
            {
                EmberDebug.LogWarning(TAG, $"No scenes found in {ScenesFolder}. Build Settings unchanged.");
                return;
            }

            var result = new List<EditorBuildSettingsScene>(EmberBuildSceneRegistry.Merge(EmberBuildSceneRegistry.ResolveDeclarations(EditorBuildSettings.globalScenes), allScenes, FindFrameworkScenePath()));

            // 仅在列表变化时才写入，避免脏标记
            var current = EditorBuildSettings.globalScenes;
            if (ScenesEqual(current, result))
                return;

            EditorBuildSettings.globalScenes = result.ToArray();
            EmberDebug.LogSuccess(TAG, $"Build Settings synced: {result.Count} scene(s) from {ScenesFolder}");
        }

        private static bool ScenesEqual(EditorBuildSettingsScene[] a, List<EditorBuildSettingsScene> b)
        {
            if (a.Length != b.Count) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].path != b[i].path || a[i].enabled != b[i].enabled)
                    return false;
            return true;
        }
    }
}
