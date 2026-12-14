// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// 布局助手 —— 复制+偏移 / 快速打组。
    /// 右键 Hierarchy → Ember → 布局助手 → 一键操作。
    /// </summary>
    public class LayoutHelperEditor : EmberEditorWindow
    {
        protected override string MenuPath => "Ember/UI 工具/布局助手";
        protected override string WindowTitle => "布局助手";
        protected override string WindowTitleEN => "Layout Helper";
        protected override Vector2 WindowSize => new(450, 500);

        private Vector2 _scroll;
        private Vector3 _offset = Vector3.zero;
        private static Vector3 s_lastOffset = Vector3.zero;

        // ======== 菜单 ========

        [MenuItem("Ember/UI 工具/布局助手", false, 61)]
        public static void ShowWindow()
        {
            var win = GetWindow<LayoutHelperEditor>();
            win.minSize = win.WindowSize;
            if (win._offset == Vector3.zero) win._offset = s_lastOffset;
            win.Show();
        }

        [MenuItem("GameObject/Ember/布局助手/打开面板", false, 1500)]
        public static void ShowFromContext() => ShowWindow();

        [MenuItem("GameObject/Ember/布局助手/复制并偏移 (沿用上次偏移)", false, 1570)]
        public static void QuickDuplicateAndMove()
        {
            var sel = Selection.activeGameObject;
            if (!sel) return;
            DuplicateAndMove(sel, s_lastOffset);
        }

        [MenuItem("GameObject/Ember/布局助手/复制并偏移 (沿用上次偏移)", true, 1570)]
        public static bool QuickDuplicateAndMoveValidate() => Selection.activeGameObject;

        [MenuItem("GameObject/Ember/布局助手/快速打组 Ctrl+G", false, 1571)]
        public static void QuickGroup()
        {
            var gos = Selection.gameObjects;
            if (gos.Length <= 1) return;
            GroupObjects(gos);
        }

        [MenuItem("GameObject/Ember/布局助手/快速打组 Ctrl+G", true, 1571)]
        public static bool QuickGroupValidate() => Selection.gameObjects.Length > 1;

        // ======== UI ========

        private void OnSelectionChange() => Repaint();

        protected override void DrawContent()
        {
            using var scroll = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = scroll.scrollPosition;
            using (new EmberOdinToolGUI.Section(L10n("XYZ Offset", "XYZ 偏移量")))
            {
                EditorGUI.BeginChangeCheck();
                _offset = EditorGUILayout.Vector3Field(GUIContent.none, _offset);
                if (EditorGUI.EndChangeCheck()) s_lastOffset = _offset;
                if (GUILayout.Button(L10n("Reset Offset", "重置偏移")))
                    _offset = s_lastOffset = Vector3.zero;
            }

            var gos = Selection.gameObjects;
            int count = gos.Length;
            using (new EmberOdinToolGUI.Section(L10n("Selection", "当前选择")))
            {
                if (count == 0)
                    EmberOdinToolGUI.Message(L10n("Select one object to duplicate or multiple objects to group.",
                        "选择一个物体可复制偏移，选择多个物体可快速打组。"));
                else if (count == 1)
                    EditorGUILayout.LabelField(new GUIContent(gos[0].name, gos[0].name), EditorStyles.wordWrappedLabel);
                else
                    EditorGUILayout.LabelField(L10n($"{count} objects selected", $"已选择 {count} 个物体"));

                var duplicate = new GUIContent(L10n("Duplicate & Move", "复制并偏移"),
                    EditorGUIUtility.IconContent("d_ToolHandleLocal").image);
                if (EmberOdinToolGUI.PrimaryButton(duplicate, count == 1))
                {
                    s_lastOffset = _offset;
                    DuplicateAndMove(gos[0], _offset);
                }

                string groupLabel = count > 1
                    ? L10n($"Group {count} Objects", $"将 {count} 个物体快速打组")
                    : L10n("Group Objects", "快速打组");
                var group = new GUIContent(groupLabel, EditorGUIUtility.IconContent("d_VerticalLayoutGroup Icon").image);
                if (EmberOdinToolGUI.PrimaryButton(group, count > 1))
                    GroupObjects(gos);
            }
        }

        // ======== 核心逻辑 ========

        private static void DuplicateAndMove(GameObject target, Vector3 offset)
        {
            Undo.IncrementCurrentGroup();
            var newObj = Object.Instantiate(target, target.transform.parent);
            if (target.scene.IsValid()) SceneManager.MoveGameObjectToScene(newObj, target.scene);
            newObj.name = target.name;
            Undo.RegisterCreatedObjectUndo(newObj, "Duplicate & Move");

            if (newObj.TryGetComponent<RectTransform>(out var rt))
                rt.anchoredPosition3D += offset;
            else
                newObj.transform.localPosition += offset;

            Selection.activeGameObject = newObj;
            Undo.SetCurrentGroupName("Layout Helper: Duplicate & Move");
        }

        private static void GroupObjects(GameObject[] targets)
        {
            if (targets == null || targets.Length == 0) return;

            Undo.IncrementCurrentGroup();
            var parent = new GameObject(targets[0].name + "_Group");
            if (targets[0].GetComponent<RectTransform>())
                parent.AddComponent<RectTransform>();
            Undo.RegisterCreatedObjectUndo(parent, "Create Group");

            if (targets[0].scene.IsValid()) SceneManager.MoveGameObjectToScene(parent, targets[0].scene);

            parent.transform.SetParent(targets[0].transform.parent);
            parent.transform.localPosition = targets[0].transform.localPosition;
            parent.transform.localRotation = targets[0].transform.localRotation;
            parent.transform.localScale = Vector3.one;

            foreach (var obj in targets)
                Undo.SetTransformParent(obj.transform, parent.transform, "Move into Group");

            Selection.activeGameObject = parent;
            Undo.SetCurrentGroupName("Layout Helper: Quick Group");
        }
    }
}
#endif
