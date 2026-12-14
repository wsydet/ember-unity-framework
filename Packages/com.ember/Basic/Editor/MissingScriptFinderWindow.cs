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
    /// 丢失脚本查找与清理工具 —— 指定一个 Prefab/场景物体，扫出所有 Missing Script 并一键移除。
    /// </summary>
    public class MissingScriptFinderWindow : EmberEditorWindow
    {
        private const string TAG = LogTags.EmberBasic + "." + nameof(MissingScriptFinderWindow);
        protected override string MenuPath => "Ember/场景工具/丢失脚本清理工具";
        protected override string WindowTitle => "丢失脚本清理工具";
        protected override string WindowTitleEN => "Missing Script Finder";
        protected override Vector2 WindowSize => new(500, 700);

        public GameObject TargetObject;

        [Serializable]
        public class ScriptInfo
        {
            public GameObject Obj;
            public string Name;
        }

        public List<ScriptInfo> MissingList = new();

        private Vector2 _scrollPos;

        // ======== 菜单 ========

        [MenuItem("Ember/场景工具/丢失脚本清理工具", false, 60)]
        private static void OpenWindow()
        {
            var win = GetWindow<MissingScriptFinderWindow>();
            win.minSize = win.WindowSize;
            win.Show();
        }

        [MenuItem("GameObject/Ember/查找丢失脚本", false, 1600)]
        public static void QuickScan()
        {
            var go = Selection.activeGameObject;
            if (!go) return;
            int count = 0;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                foreach (var c in t.GetComponents<Component>())
                {
                    if (c == null) { count++; break; }
                }
            }
            if (count > 0)
            {
                var win = GetWindow<MissingScriptFinderWindow>();
                win.TargetObject = go;
                win.Scan();
                win.Show();
            }
            else
                EditorUtility.DisplayDialog("Ember", "未发现丢失脚本。", "OK");
        }

        [MenuItem("GameObject/Ember/查找丢失脚本", true, 1600)]
        public static bool QuickScanValidate() => Selection.activeGameObject;

        // ======== UI ========

        private GameObject _scannedTarget;

        protected override void DrawContent()
        {
            using (new EmberOdinToolGUI.Section(L10n("Target Object", "目标物体")))
            {
                TargetObject = (GameObject)EditorGUILayout.ObjectField(TargetObject, typeof(GameObject), true);
                if (!TargetObject || TargetObject != _scannedTarget)
                {
                    _scannedTarget = null;
                    MissingList.Clear();
                    _scrollPos = Vector2.zero;
                }

                var scan = new GUIContent(L10n("Scan Missing Scripts", "扫描丢失脚本"),
                    EditorGUIUtility.IconContent("d_ViewToolOrbit").image);
                if (EmberOdinToolGUI.PrimaryButton(scan, TargetObject))
                    Scan();
            }

            if (!_scannedTarget)
            {
                EmberOdinToolGUI.Message(TargetObject
                    ? L10n("Scan the current target to refresh results.", "请重新扫描当前目标以获取结果。")
                    : L10n("Select a prefab or scene object to scan its hierarchy.", "请选择预制体或场景物体，扫描其自身及所有子节点。"));
                return;
            }

            MissingList.RemoveAll(info => info == null || !info.Obj);
            if (MissingList.Count == 0)
            {
                EmberOdinToolGUI.Message(L10n("No objects with missing scripts.", "未发现有丢失脚本的物体。"));
                return;
            }

            EmberOdinToolGUI.Title(L10n($"Objects with missing scripts: {MissingList.Count}",
                $"含丢失脚本的物体：{MissingList.Count} 个"));
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos))
            {
                _scrollPos = scroll.scrollPosition;
                foreach (var info in MissingList)
                {
                    using var row = new EmberOdinToolGUI.Section(null);
                    using var line = new EditorGUILayout.HorizontalScope();
                    EditorGUILayout.LabelField(new GUIContent(info.Name, info.Name), EditorStyles.wordWrappedLabel,
                        GUILayout.MinWidth(40));
                    if (GUILayout.Button(L10n("Ping", "定位"), GUILayout.Width(60)))
                    {
                        EditorGUIUtility.PingObject(info.Obj);
                        Selection.activeGameObject = info.Obj;
                    }
                }
            }

            var remove = new GUIContent(L10n("Remove All Missing Scripts", "移除所有丢失脚本"),
                EditorGUIUtility.IconContent("d_TreeEditor.Trash").image);
            if (EmberOdinToolGUI.PrimaryButton(remove))
                RemoveAll();
        }

        // ======== 核心逻辑 ========

        private void Scan()
        {
            _scannedTarget = TargetObject;
            _scrollPos = Vector2.zero;
            MissingList.Clear();
            if (!TargetObject) return;
            ScanHierarchy(TargetObject);
            EmberDebug.Log(TAG, $"[Ember] Found {MissingList.Count} missing script(s) in '{TargetObject.name}'.");
        }

        private void ScanHierarchy(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                foreach (var c in t.GetComponents<Component>())
                {
                    if (c == null) { MissingList.Add(new ScriptInfo { Obj = t.gameObject, Name = t.gameObject.name }); break; }
                }
            }
        }

        private void RemoveAll()
        {
            if (!TargetObject || TargetObject != _scannedTarget || MissingList.Count == 0) return;
            if (!EditorUtility.DisplayDialog(L10n("Confirm", "确认移除"),
                L10n("Remove all missing scripts? This can be undone.", "确定要移除所有丢失的脚本吗？此操作可以撤销。"),
                L10n("Yes", "确定"), L10n("Cancel", "取消")))
                return;

            Undo.RegisterFullObjectHierarchyUndo(TargetObject, "Remove Missing Scripts");
            int removed = 0;
            foreach (var info in MissingList)
            {
                if (info.Obj)
                    removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(info.Obj);
            }

            if (PrefabUtility.IsPartOfAnyPrefab(TargetObject))
                PrefabUtility.RecordPrefabInstancePropertyModifications(TargetObject);

            AssetDatabase.SaveAssets();
            EmberDebug.LogCleanup(TAG, $"[Ember] Removed {removed} missing script(s).");
            Scan();
        }
    }
}
#endif
