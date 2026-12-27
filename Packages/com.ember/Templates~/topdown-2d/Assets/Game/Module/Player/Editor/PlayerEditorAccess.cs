using System;
using Ember.Core;
using Ember.Core.Editor;
using UnityEditor;

namespace Game.Player.Editor
{

    public static class TopdownExampleAccess
    {
        public static void Require()
        {
            var result = EmberSceneModeService.Resolve();
            result.Check();
            if (result.State != SceneModeState.Ready || result.Proof.ProjectId != "topdown-2d" ||
                result.Proof.Mode != EmberSceneMode.Example || !PlayerEditorAccess.ModuleEnabled ||
                !EmberProjectSetup.IsTemplateActive("topdown-2d") || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorUtility.IsDirty(result.Proof.Config) ||
                AssetDatabase.AssetPathToGUID(TopdownLevelIdentity.ExamplePath) != "4124c234681aec670e9a386bea90ebe6" ||
                AssetDatabase.AssetPathToGUID("Assets/Game/Scenes/TopdownArena.unity") != "1d2439f3696561c43aca96e67c74beb7" ||
                !Array.Exists(result.Proof.Entries, x => x.Key == "Example.Gameplay" && x.Path == TopdownLevelIdentity.ExamplePath) ||
                !Array.Exists(result.Proof.Entries, x => x.Key == "Example.Gameplay.level.57187c8a32794074a4635ffb2874b434" &&
                    x.Path == "Assets/Game/Scenes/TopdownArena.unity") ||
                !Array.Exists(result.Required, x => x == TopdownLevelIdentity.ExamplePath) ||
                !Array.Exists(result.Required, x => x == "Assets/Game/Scenes/TopdownArena.unity"))
                throw new InvalidOperationException("请先核对俯视示例模式、关卡 GUID 及接入清单。");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.isDirty || string.IsNullOrEmpty(scene.path))
                    throw new InvalidOperationException("请先保存编辑场景。");
            }
        }
    }

    internal static class PlayerEditorAccess
    {
        #region 外部方法
        internal static bool ModuleEnabled=>((EmberModuleAttribute)Attribute.GetCustomAttribute(typeof(PlayerModule),typeof(EmberModuleAttribute)))?.Enabled==true;
        internal static bool Available=>EmberExtensionProject.IsEnabled(EmberExtensionProject.FsmBlueprint)&&EmberProjectSetup.IsTemplateActive("topdown-2d")&&ModuleEnabled;
        internal static void RequireWrite()
        {
            if(!Available||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)
                throw new InvalidOperationException("俯视玩家工具需要所属活动模板、启用 Player 模块及空闲编辑状态。");
        }
        #endregion
    }
}
