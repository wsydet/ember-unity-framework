// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Ember.Basic;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// 碰撞体可视化助手 —— 一键切换 2D 碰撞体填充透明度 / 3D Gizmos 线框显示。
    /// </summary>
    public class ColliderHelperEditor : EmberEditorWindow
    {
        private const string TAG = LogTags.EmberBasic + "." + nameof(ColliderHelperEditor);
        protected override string MenuPath => "Ember/场景工具/碰撞体可视化助手";
        protected override string WindowTitle => "碰撞体可视化";
        protected override string WindowTitleEN => "Collider Visibility";
        protected override Vector2 WindowSize => new(400, 350);

        private Vector2 _scrollPos;

        // ======== 菜单入口 ========

        [MenuItem("Ember/场景工具/碰撞体可视化助手", false, 60)]
        public static void ShowWindow()
        {
            var win = GetWindow<ColliderHelperEditor>();
            win.minSize = win.maxSize = win.WindowSize;
            win.Show();
        }

        // ---- 右键菜单：GameObject/碰撞体显示 ----

        [MenuItem("GameObject/Ember/碰撞体显示/打开面板", false, 1000)]
        public static void ShowWindowFromContext() => ShowWindow();

        [MenuItem("GameObject/Ember/碰撞体显示/切换 2D 碰撞体填充", false, 1050)]
        public static void Toggle2DFromContext() => Toggle2DFill();

        [MenuItem("GameObject/Ember/碰撞体显示/切换 2D 碰撞体填充", true, 1050)]
        public static bool Toggle2DValidate() => Selection.activeGameObject != null && (Selection.activeGameObject.GetComponent<Collider2D>() != null || Selection.activeGameObject.GetComponentInChildren<Collider2D>() != null);

        [MenuItem("GameObject/Ember/碰撞体显示/切换 3D Gizmos 显示", true, 1051)]
        public static bool Toggle3DValidate() => Selection.activeGameObject != null && (Selection.activeGameObject.GetComponent<Collider>() != null || Selection.activeGameObject.GetComponentInChildren<Collider>() != null);

        [MenuItem("GameObject/Ember/碰撞体显示/切换 3D Gizmos 显示", false, 1051)]
        public static void Toggle3DFromContext() => ToggleGizmos();

        protected override void DrawContent()
        {
            using var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos);
            _scrollPos = scroll.scrollPosition;
            using (new EmberOdinToolGUI.Section(L10n("2D Collider Fill", "2D 碰撞体填充")))
            {
                float? alpha = Get2DFillAlpha();
                bool visible = alpha > 0.05f;
                if (alpha.HasValue)
                    EditorGUILayout.LabelField(L10n($"Opacity: {alpha.Value:P0}", $"不透明度：{alpha.Value:P0}"));
                else
                    EmberOdinToolGUI.Message(L10n("2D fill is unavailable in this project's physics settings.",
                        "当前项目的物理设置不提供 2D 填充选项。"));
                string label = visible ? L10n("Hide 2D Fill", "隐藏 2D 填充") : L10n("Show 2D Fill", "显示 2D 填充");
                var button = new GUIContent(label, EditorGUIUtility.IconContent("BoxCollider2D Icon").image);
                if (EmberOdinToolGUI.PrimaryButton(button, alpha.HasValue))
                    Toggle2DFill();
            }

            using (new EmberOdinToolGUI.Section(L10n("Scene Gizmos", "场景 Gizmos")))
            {
                var view = SceneView.lastActiveSceneView;
                bool visible = view && view.drawGizmos;
                if (!view)
                    EmberOdinToolGUI.Message(L10n("Open a Scene view first.", "请先打开场景视图。"));
                else
                    EmberOdinToolGUI.Message(visible
                        ? L10n("On · Affects all Gizmos in the Scene view.", "已开启，影响场景视图中的所有 Gizmos。")
                        : L10n("Off · Affects all Gizmos in the Scene view.", "已关闭，影响场景视图中的所有 Gizmos。"));
                string label = visible ? L10n("Hide Gizmos", "隐藏 Gizmos") : L10n("Show Gizmos", "显示 Gizmos");
                var button = new GUIContent(label, EditorGUIUtility.IconContent("BoxCollider Icon").image);
                if (EmberOdinToolGUI.PrimaryButton(button, view))
                    ToggleGizmos();
            }
        }

        private static float? Get2DFillAlpha()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/Physics2DSettings.asset");
            if (assets.Length == 0) return null;
            using var so = new SerializedObject(assets[0]);
            return so.FindProperty("m_GizmoColor")?.colorValue.a;
        }

        private static void Toggle2DFill()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/Physics2DSettings.asset");
            if (assets.Length == 0) return;
            using var so = new SerializedObject(assets[0]);
            var prop = so.FindProperty("m_GizmoColor");
            if (prop == null) return;

            var c = prop.colorValue;
            if (c.a > 0.01f) { EditorPrefs.SetFloat("Ember_LastPhysics2DAlpha", c.a); c.a = 0f; }
            else { c.a = EditorPrefs.GetFloat("Ember_LastPhysics2DAlpha", 0.5f); if (c.a < 0.1f) c.a = 0.5f; }
            prop.colorValue = c;
            so.ApplyModifiedProperties();
            InternalEditorUtility.RepaintAllViews();
        }

        private static void ToggleGizmos()
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv != null) { sv.drawGizmos = !sv.drawGizmos; sv.Repaint(); }
            else EmberDebug.LogWarning(TAG, "No active Scene View found.");
        }
    }
}
#endif
