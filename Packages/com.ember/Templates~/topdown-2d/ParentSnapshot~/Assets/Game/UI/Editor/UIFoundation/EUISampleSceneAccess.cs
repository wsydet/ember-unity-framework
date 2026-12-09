using System;
using Ember.Core.Editor;
using Ember.Resource.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Game.UI.Editor
{
    /// <summary>明确选择示例场景；不自动加入正式BuildSettings或正常导航。</summary>
    public static class EUISampleSceneAccess
    {
        public static string ScenePath => EmberArtRules.ResolveSampleRoot() + "/UIFoundation/Scenes/UIFoundationSamples.unity";

        [MenuItem("Ember/UI/打开公共UI示例场景")]
        private static void Open()
        {
            if (!EmberProjectSetup.IsTemplateActive("base")) throw new InvalidOperationException("需要活动base体系。");
            if (!System.IO.File.Exists(ScenePath)) throw new InvalidOperationException("Sample scene is missing.");
            if (EditorApplication.isPlaying)
            {
                if (SceneManager.GetSceneByPath(ScenePath).IsValid()) return;
                EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            }
            else EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }
        [MenuItem("Ember/UI/打开公共UI示例场景", true)]
        private static bool CanOpen() => EmberProjectSetup.IsTemplateActive("base");
    }
}
