using System;
using Ember.Core.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;

namespace Ember.BuildPipeline.Editor
{
    public sealed class EmberSceneBuildProcessor : IProcessSceneWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => int.MaxValue;
        static Action<Scene> inject;
        static bool done;
        static BuildTarget platform;
        static string output;
        internal static void Clear() { inject = null; done = false; }
        internal static void Begin(BuildPlayerOptions options)
        {
            platform = options.target;
            output = options.locationPathName;
            inject = EmberSceneModeService.BuildInjector(options.scenes);
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (inject == null || report == null || !UnityEditor.BuildPipeline.isBuildingPlayer) return;
            try
            {
                if (platform != report.summary.platform || output != report.summary.outputPath)
                    throw new BuildFailedException("构建目标或位置变化");
                if (scene.path != EmberBuildSceneRegistry.ResolveBootstrap()) return;
                if (done) throw new BuildFailedException("启动场景重复处理");
                inject(scene);
                done = true;
            }
            catch { Clear(); throw; }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            try
            {
                if (inject != null && !done) throw new BuildFailedException("没有处理本次启动场景，请清理构建缓存再试。");
            }
            finally { Clear(); }
        }
    }
}
