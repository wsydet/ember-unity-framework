using Ember.LevelAuthoring.Editor;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;

namespace Game.State.Editor
{
    /// <summary>平台模板的关卡工作区快捷入口，沿用通用菜单的布局切换与恢复流程。</summary>
    [InitializeOnLoad]
    internal static class PlatformerWorkspaceToolbar
    {
        #region 内部参数
        private const string ELEMENT = "2D 平台跳跃/关卡工作区";
        private const string MENU = "Ember/场景工具/关卡制作/切换关卡工作区";
        private static bool? _visible;
        private static EmberWorkspaceLayout _layout, _expected;
        private static double _nextCheck;
        #endregion

        #region 内部方法
        static PlatformerWorkspaceToolbar()
        {
            EditorApplication.update += RefreshVisibility;
        }

        private static void RefreshVisibility()
        {
            if (EditorApplication.timeSinceStartup < _nextCheck || EditorApplication.isUpdating ||
                EditorApplication.isCompiling) return;
            _nextCheck = EditorApplication.timeSinceStartup + 1;
            bool visible = PlatformerLevelAuthoringAdapter.Available;
            if (_visible == visible)
            {
                if (visible && _layout != EmberLevelAccess.CurrentLayout)
                {
                    _layout = EmberLevelAccess.CurrentLayout;
                    MainToolbar.Refresh(ELEMENT);
                }
                return;
            }
            // Unity 会把已有工具栏布局中新注册的按钮初始置为隐藏。只在可用性变化时同步。
            foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window.GetType().FullName != "UnityEditor.MainToolbarWindow") continue;
                foreach (var overlay in window.overlayCanvas.overlays)
                {
                    if (overlay.id != ELEMENT) continue;
                    overlay.displayed = visible;
                    _visible = visible;
                    if (visible) _layout = EmberLevelAccess.CurrentLayout;
                    MainToolbar.Refresh(ELEMENT);
                    return;
                }
            }
        }

        private static string Label(EmberWorkspaceLayout layout) => layout switch
        {
            EmberWorkspaceLayout.Development => "开发",
            EmberWorkspaceLayout.Making => "关卡编辑",
            EmberWorkspaceLayout.Automatic => "自动四区",
            EmberWorkspaceLayout.Recovery => "待恢复",
            _ => "布局未知"
        };

        private static void ShowMenu(Rect rect)
        {
            var current = EmberLevelAccess.CurrentLayout;
            var menu = new GenericMenu();
            if (current == EmberWorkspaceLayout.Development || current == EmberWorkspaceLayout.Making)
            {
                foreach (var layout in new[] { EmberWorkspaceLayout.Development, EmberWorkspaceLayout.Making })
                {
                    var item = new GUIContent(Label(layout));
                    if (layout == current) menu.AddDisabledItem(item, true);
                    else menu.AddItem(item, false, () => QueueSwitch(current));
                }
            }
            else if (current != EmberWorkspaceLayout.Unknown)
                menu.AddItem(new GUIContent("恢复切换前布局"), false, () => QueueSwitch(current));
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("布局设置…"), false,
                () => EditorApplication.ExecuteMenuItem("Ember/场景工具/关卡制作/工作区布局设置"));
            menu.DropDown(rect);
        }

        private static void QueueSwitch(EmberWorkspaceLayout current)
        {
            _expected = current;
            // 加载布局会销毁当前工具栏，等点击事件结束后再执行并复核权限。
            EditorApplication.delayCall -= Switch;
            EditorApplication.delayCall += Switch;
        }

        private static void Switch()
        {
            if (PlatformerLevelAuthoringAdapter.Available && EmberLevelAccess.CurrentLayout == _expected)
                EditorApplication.ExecuteMenuItem(MENU);
        }
        #endregion

        #region 外部方法
        [MainToolbarElement(ELEMENT, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 101)]
        public static MainToolbarElement Create()
        {
            return new MainToolbarDropdown(new MainToolbarContent
            {
                text = Label(EmberLevelAccess.CurrentLayout),
                tooltip = "当前 Ember 工作区 · 切换布局或设置布局文件"
            }, ShowMenu) { displayed = PlatformerLevelAuthoringAdapter.Available };
        }
        #endregion
    }
}
