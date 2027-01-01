using System;
using Ember.Core.Editor;
using UnityEditor;

namespace Ember.LevelAuthoring.Editor
{
    public enum EmberWorkspaceLayout { Development, Making, Automatic, Recovery, Unknown }

    [InitializeOnLoad]
    public static class EmberLevelAccess
    {
        #region 内部方法
        static EmberLevelAccess()
        {
            EmberConditionalMenu.Register("Ember/场景工具/2D 关卡工作台", () => Available, () => EmberLevelWorkbench.OpenFourPane(), priority: 60);
            EmberLevelWorkbench.RegisterPanels();
            EmberLevelWorkspace.Register();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static bool Available => EmberExtensionProject.IsEnabled(EmberExtensionProject.LevelAuthoring);
        /// <summary>Ember 记录的工作区状态，手工加载外部布局不会更新此记录。</summary>
        public static EmberWorkspaceLayout CurrentLayout => EmberLevelWorkspace.CurrentLayout;
        public static void RequireWrite() => EmberExtensionProject.Require(EmberExtensionProject.LevelAuthoring, true);
        public static bool Allows(string owner, Func<bool> enabled)
        {
            if (!Available || owner == null || owner != "" && !EmberProjectSetup.IsTemplateActive(owner)) return false;
            try { return enabled?.Invoke() ?? false; } catch (Exception) { return false; }
        }
        #endregion
    }
}
