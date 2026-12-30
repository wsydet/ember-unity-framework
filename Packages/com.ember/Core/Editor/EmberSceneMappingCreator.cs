using System;
using System.IO;
using Ember.UPMManager.Editor;
using Ember.Core;
using UnityEditor;
using UnityEngine;
using Ember.Basic;

namespace Ember.Core.Editor
{
    /// <summary>
    /// Unity 启动时自动检测并创建 EmberSceneMapping.asset（如果不存在）。
    /// 创建时自动扫描所有 EmberGameState 子类并匹配同名场景。
    /// 供 EmberProjectSetup 显式调用（EnsureAndRescan），保证场景生成后映射立即刷新。
    /// </summary>
    [InitializeOnLoad]
    public class EmberSceneMappingCreator
    {
        private const string TAG = LogTags.CoreEditor;
        private const string MappingAssetPath = "Assets/Ember/Editor/SOs/EmberSceneMapping.asset";

        static EmberSceneMappingCreator()
        {
            EditorApplication.delayCall += EnsureExists;
        }

        /// <summary>确保映射 SO 存在（多层建目录，兼容全新项目无 Assets/Editor 的情况）。</summary>
        public static void EnsureExists()
        {
            if (EmberSceneModeControls.Busy) return;
            // 自动补齐不打断编辑，项目中心显式重扫时再报告拒绝原因。
            Ensure(false);
        }

        /// <summary>项目中心后处理允许本次操作持有门禁，其他占用及编辑器忙均拒绝。</summary>
        public static void EnsureAndRescan()
        {
            string reason = Ensure(true);
            if (reason != null) throw new InvalidOperationException(reason);
        }

        private static string CheckTarget(string[] ids, bool busy, bool occupied, bool dirty)
        {
            if (busy) return "编辑器正在编译、更新、播放或构建，不能写入场景映射。";
            if (ids.Length > 1) return "存在多个 EmberSceneMapping，请先消歧再重扫。";
            if (ids.Length == 0 && occupied) return "场景映射默认路径已占用：" + MappingAssetPath;
            if (dirty) return "场景映射有未保存的修改，请先处理草稿。";
            return null;
        }

        private static string Ensure(bool rescan)
        {
            if (EmberTemplateUnload.EmptySource) return "未加载模板，保留空场景映射。";
            bool busy = EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                UnityEditor.BuildPipeline.isBuildingPlayer;
            if (busy) return CheckTarget(Array.Empty<string>(), true, false, false);
            try { EmberProjectOperationGate.EnsureAvailable(); }
            catch (InvalidOperationException ex) { return ex.Message; }

            var ids = AssetDatabase.FindAssets("t:EmberSceneMapping");
            var path = ids.Length == 1 ? AssetDatabase.GUIDToAssetPath(ids[0]) : MappingAssetPath;
            var mapping = ids.Length == 1 ? AssetDatabase.LoadAssetAtPath<EmberSceneMapping>(path) : null;
            string reason = CheckTarget(ids, false, File.Exists(MappingAssetPath) ||
                !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(MappingAssetPath)), mapping && EditorUtility.IsDirty(mapping));
            if (reason != null) return reason;

            if (ids.Length == 0)
            {
                EnsureFolderMultiLevel(MappingAssetPath);
                mapping = ScriptableObject.CreateInstance<EmberSceneMapping>();
                mapping.PopulateFromStates();
                AssetDatabase.CreateAsset(mapping, MappingAssetPath);
            }
            else
            {
                if (!mapping || !path.StartsWith("Assets/", StringComparison.Ordinal))
                    return "场景映射不可写：" + path;
                string before = EditorJsonUtility.ToJson(mapping);
                if (rescan && path == MappingAssetPath) mapping.PopulateFromStates();
                else mapping.MergeNewStates();
                if (before == EditorJsonUtility.ToJson(mapping))
                {
                    if (rescan) EmberSceneMapping.NotifyScan();
                    return null;
                }
                if (!rescan && !EmberSceneModeService.Declared)
                {
                    EmberSceneMapping.NotifyScan();
                    return null;
                }
                EditorUtility.SetDirty(mapping);
            }
            AssetDatabase.SaveAssetIfDirty(mapping);
            EmberSceneMapping.NotifyScan();
            EmberDebug.LogSuccess(TAG, $"场景映射已更新 {path}（{mapping.entries.Count} 个状态条目）。");
            return null;
        }

        /// <summary>按 assetPath 逐级创建目录（AssetDatabase.CreateFolder 只支持单层且要求父目录已存在）。</summary>
        private static void EnsureFolderMultiLevel(string assetPath)
        {
            var dir = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            if (string.IsNullOrEmpty(dir)) return;

            var parts = dir.Split('/');
            var current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                var parent = current;
                current += "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(current))
                    AssetDatabase.CreateFolder(parent, parts[i]);
            }
        }
    }
}
