// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Ember.Basic;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// 预制体应用工具 —— 扫描场景中有 Override 的 Prefab 实例，批量/单独 Apply 回源预制体。
    /// </summary>
    public class PrefabApplyTool : EmberEditorWindow
    {
        private const string TAG = LogTags.EmberBasic + "." + nameof(PrefabApplyTool);
        protected override string MenuPath => "Ember/场景工具/预制体应用工具";
        protected override string WindowTitle => "预制体应用工具";
        protected override string WindowTitleEN => "Prefab Apply";
        protected override Vector2 WindowSize => new(600, 700);

        [Serializable]
        public class PrefabNode
        {
            public GameObject Obj;
            public string Path;
            public GameObject Asset;
        }

        [HideInInspector] public List<PrefabNode> Modified = new();
        private bool _includeNested;
        private Vector2 _scrollPos;

        // ======== 菜单 ========

        [MenuItem("Ember/场景工具/预制体应用工具", false, 60)]
        private static void OpenWindow()
        {
            var win = GetWindow<PrefabApplyTool>();
            win.minSize = win.WindowSize;
            win.Scan();
            win.Show();
        }

        [MenuItem("GameObject/Ember/预制体改动/应用选中到预制体", false, 1700)]
        public static void QuickApplySelected()
        {
            var go = Selection.activeGameObject;
            if (!go || !PrefabUtility.IsAnyPrefabInstanceRoot(go))
            { EditorUtility.DisplayDialog("Ember", "请选中一个预制体实例的根节点。", "OK"); return; }
            ApplyPrefabNode(go);
            EmberDebug.LogSuccess(TAG, $"[Ember] Applied: {go.name}");
        }

        [MenuItem("GameObject/Ember/预制体改动/应用选中到预制体", true, 1700)]
        public static bool QuickApplyValidate() =>
            Selection.activeGameObject && PrefabUtility.IsAnyPrefabInstanceRoot(Selection.activeGameObject);

        [MenuItem("GameObject/Ember/预制体改动/扫描所有改动", false, 1701)]
        public static void QuickScanOpen()
        {
            var win = GetWindow<PrefabApplyTool>();
            win.minSize = win.WindowSize;
            win.Scan();
            win.Show();
        }

        // ======== UI ========

        protected override void DrawContent()
        {
            using (new EmberOdinToolGUI.Section(L10n("Scene Scan", "场景扫描")))
            {
                EmberOdinToolGUI.Message(L10n("Scan for instance overrides, then apply changes to the source prefab.",
                    "扫描有改动的预制体实例，可将改动应用到源预制体。"));
                _includeNested = EditorGUILayout.ToggleLeft(L10n("Include nested prefabs", "包含嵌套预制体"), _includeNested);
                if (EmberOdinToolGUI.PrimaryButton(L10n("Scan Scene", "扫描场景")))
                {
                    _scrollPos = Vector2.zero;
                    Scan();
                }
            }

            Modified.RemoveAll(node => node == null || !node.Obj);
            int count = Modified.Count;
            if (count == 0)
            {
                EmberOdinToolGUI.Message(L10n("No modified instances to display.", "暂无有改动的预制体实例。"));
                return;
            }

            EmberOdinToolGUI.Title(L10n($"Modified instances: {count}", $"改动实例：{count}"));
            GameObject pending = null;
            bool revert = false;
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos))
            {
                _scrollPos = scroll.scrollPosition;
                foreach (var node in Modified)
                {
                    using var row = new EmberOdinToolGUI.Section(null);
                    EditorGUILayout.LabelField(new GUIContent(node.Obj.name, node.Obj.name), EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(new GUIContent(node.Path, node.Path), EditorStyles.wordWrappedLabel);
                    using var actions = new EditorGUILayout.HorizontalScope();
                    if (GUILayout.Button(L10n("Apply", "应用"))) pending = node.Obj;
                    if (GUILayout.Button(L10n("Revert", "还原")))
                    {
                        pending = node.Obj;
                        revert = true;
                    }
                }
            }

            var applyAll = new GUIContent(L10n($"Apply All Changes ({count})", $"应用所有改动（{count}）"),
                EditorGUIUtility.IconContent("SaveActive").image);
            bool apply = EmberOdinToolGUI.PrimaryButton(applyAll);
            // 应用或还原都会重建列表，等所有行绘制完再处理。
            if (pending)
            {
                if (revert) RevertPrefabNode(pending);
                else ApplyPrefabNode(pending);
                Scan();
            }
            else if (apply && EditorUtility.DisplayDialog(L10n("Confirm", "确认"),
                L10n($"Apply changes to {count} prefabs?", $"确定将改动应用到 {count} 个预制体吗？"),
                L10n("Yes", "确定"), L10n("Cancel", "取消")))
                ApplyAll();
        }

        // ======== 核心逻辑 ========

        private void Scan()
        {
            Modified.Clear();
            var all = FindObjectsByType<GameObject>(FindObjectsInactive.Include);
            foreach (var go in all)
            {
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(go)) continue;
                if (!PrefabUtility.HasPrefabInstanceAnyOverrides(go, false)) continue;

                // 默认只显示顶层预制体（父级不是另一个 Prefab 实例的），排除嵌套变体
                if (!_includeNested && PrefabUtility.IsPartOfAnyPrefab(go.transform.parent)) continue;

                var asset = PrefabUtility.GetCorrespondingObjectFromSource(go);
                Modified.Add(new PrefabNode { Obj = go, Path = AssetDatabase.GetAssetPath(asset), Asset = asset });
            }
        }

        private void ApplyAll()
        {
            for (int i = Modified.Count - 1; i >= 0; i--)
                if (Modified[i].Obj) ApplyPrefabNode(Modified[i].Obj);
            AssetDatabase.SaveAssets();
            Scan();
        }

        private static void ApplyPrefabNode(GameObject root)
        {
            try { PrefabUtility.ApplyPrefabInstance(root, InteractionMode.UserAction); }
            catch (Exception e) { EmberDebug.LogError(TAG, $"[Ember] Apply failed: {root.name}\n{e.Message}"); }
        }

        private static void RevertPrefabNode(GameObject root)
        {
            PrefabUtility.RevertPrefabInstance(root, InteractionMode.UserAction);
        }
    }
}
#endif
