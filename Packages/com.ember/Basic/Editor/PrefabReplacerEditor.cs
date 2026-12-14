// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Ember.Basic;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// 资产替换工具 —— 选中场景中的物体，一键替换为指定 Prefab（保留位置/旋转/缩放/名称）。
    /// </summary>
    public class PrefabReplacerEditor : EmberEditorWindow
    {
        private const string TAG = LogTags.EmberBasic + "." + nameof(PrefabReplacerEditor);
        protected override string MenuPath => "Ember/场景工具/资产替换工具";
        protected override string WindowTitle => "资产替换工具";
        protected override string WindowTitleEN => "Prefab Replacer";
        protected override Vector2 WindowSize => new(500, 600);

        private GameObject _targetPrefab;
        private bool _keepPosition = true;
        private bool _keepRotation = true;
        private bool _keepScale = true;
        private bool _keepName;

        private static GameObject s_lastPrefab;

        // ======== 菜单 ========

        [MenuItem("Ember/场景工具/资产替换工具", false, 60)]
        public static void ShowWindow()
        {
            var win = GetWindow<PrefabReplacerEditor>();
            win.minSize = win.WindowSize;
            if (s_lastPrefab) win._targetPrefab = s_lastPrefab;
            win.Show();
        }

        [MenuItem("GameObject/Ember/资产替换/打开面板", false, 1800)]
        public static void ShowFromContext() => ShowWindow();

        [MenuItem("GameObject/Ember/资产替换/替换选中为上次预制体", false, 1870)]
        public static void QuickReplace()
        {
            if (!s_lastPrefab) return;
            int count = ReplaceSelected(s_lastPrefab, true, true, true, false);
            EmberDebug.LogSuccess(TAG, $"[Ember] Replaced {count} objects with '{s_lastPrefab.name}'.");
        }

        [MenuItem("GameObject/Ember/资产替换/替换选中为上次预制体", true, 1870)]
        public static bool QuickReplaceValidate() => s_lastPrefab && Selection.gameObjects.Length > 0;

        // ======== UI ========

        private Vector2 _scrollPos;

        private void OnSelectionChange() => Repaint();

        protected override void DrawContent()
        {
            int count = Selection.gameObjects.Length;
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos))
            {
                _scrollPos = scroll.scrollPosition;
                using (new EmberOdinToolGUI.Section(L10n("Target Prefab", "目标预制体")))
                {
                    EditorGUI.BeginChangeCheck();
                    _targetPrefab = (GameObject)EditorGUILayout.ObjectField(_targetPrefab, typeof(GameObject), false);
                    if (EditorGUI.EndChangeCheck() && _targetPrefab) s_lastPrefab = _targetPrefab;

                    if (_targetPrefab)
                    {
                        var rect = EditorGUILayout.GetControlRect(false, 100f, GUILayout.ExpandWidth(true));
                        var preview = AssetPreview.GetAssetPreview(_targetPrefab);
                        if (preview)
                            GUI.DrawTexture(rect, preview, ScaleMode.ScaleToFit);
                        else if (AssetPreview.IsLoadingAssetPreviews())
                            Repaint();
                        else
                            GUI.Label(rect, L10n("Preview unavailable", "暂无预览"), EditorStyles.centeredGreyMiniLabel);
                    }
                    else
                        EmberOdinToolGUI.Message(L10n("Select or drop a prefab here.", "请选择预制体或将其拖入上方。"));
                }

                using (new EmberOdinToolGUI.Section(L10n("Replacement Options", "替换选项")))
                {
                    _keepPosition = EditorGUILayout.ToggleLeft(L10n("Keep Position", "保留坐标"), _keepPosition);
                    _keepRotation = EditorGUILayout.ToggleLeft(L10n("Keep Rotation", "保留旋转"), _keepRotation);
                    _keepScale = EditorGUILayout.ToggleLeft(L10n("Keep Scale", "保留缩放"), _keepScale);
                    _keepName = EditorGUILayout.ToggleLeft(L10n("Keep Original Name", "保留原名称"), _keepName);
                }
                if (count == 0)
                    EmberOdinToolGUI.Message(L10n("Select objects in the scene.", "请在场景中选择物体。"));
                else
                    EmberOdinToolGUI.Title(L10n($"Selected objects: {count}", $"已选择 {count} 个物体"));
            }

            var button = new GUIContent(L10n($"Replace Selected ({count})", $"替换选中的物体（{count}）"),
                EditorGUIUtility.IconContent("Prefab Icon").image);
            if (EmberOdinToolGUI.PrimaryButton(button, count > 0 && _targetPrefab) &&
                EditorUtility.DisplayDialog(L10n("Confirm", "确认替换"),
                    L10n($"Replace {count} objects with '{_targetPrefab.name}'?", $"将 {count} 个物体替换为 '{_targetPrefab.name}' 吗？"),
                    L10n("Yes", "确定"), L10n("Cancel", "取消")))
            {
                s_lastPrefab = _targetPrefab;
                ReplaceSelected(_targetPrefab, _keepPosition, _keepRotation, _keepScale, _keepName);
            }
        }

        // ======== 核心逻辑 ========

        private static int ReplaceSelected(GameObject prefab, bool keepPos, bool keepRot, bool keepScale, bool keepName)
        {
            var targets = Selection.gameObjects;
            if (targets.Length == 0 || !prefab) return 0;

            List<GameObject> created = new();
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();

            foreach (var old in targets)
            {
                if (!old) continue;
                var newObj = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Undo.RegisterCreatedObjectUndo(newObj, "Replace Prefab");
                newObj.transform.SetParent(old.transform.parent);
                if (keepPos) newObj.transform.position = old.transform.position;
                if (keepRot) newObj.transform.rotation = old.transform.rotation;
                if (keepScale) newObj.transform.localScale = old.transform.localScale;
                if (keepName) newObj.name = old.name;
                Undo.DestroyObjectImmediate(old);
                created.Add(newObj);
            }

            Undo.SetCurrentGroupName("Batch Replace Prefabs");
            Undo.CollapseUndoOperations(group);
            Selection.objects = created.ToArray();
            return created.Count;
        }
    }
}
#endif
