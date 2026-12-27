using System.IO;
using UnityEditor.Build;

namespace Ember.BuildPipeline.Editor
{
    /// <summary>校验 Unity 最终 options（Profile options 是叠加值）；原生入口不虚构 metadata。</summary>
    public sealed class EmberBuildPlayerProcessor : BuildPlayerProcessor
    {
        public override int callbackOrder => int.MaxValue;
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            EmberSceneBuildProcessor.Clear();
            var request = EmberBuildRunner.ActiveRequest;
            if (request != null || Ember.Core.Editor.EmberBuildSceneRegistry.Guarded)
            {
                try
                {
                    request?.CheckSnapshot();
                    Ember.Core.Editor.EmberBuildSceneRegistry.ValidateBuild(context.BuildPlayerOptions.scenes,
                        context.BuildPlayerOptions.target, request == null, request?.proof, (context.BuildPlayerOptions.options & UnityEditor.BuildOptions.Development) != 0);
                }
                catch (System.Exception error) { throw new BuildFailedException(error); }
            }
            if (request == null)
            {
                if (Ember.Core.Editor.EmberSceneModeService.Declared &&
                    (File.Exists(context.BuildPlayerOptions.locationPathName) || Directory.Exists(context.BuildPlayerOptions.locationPathName)
                    && Directory.GetFileSystemEntries(context.BuildPlayerOptions.locationPathName).Length > 0))
                    throw new BuildFailedException("请为本次构建指定新输出位置，保留已有产物。");
                EmberSceneBuildProcessor.Begin(context.BuildPlayerOptions);
                return;
            }
            EmberBuildPlatform.ValidateActual(request, context.BuildPlayerOptions);
            string path = Path.Combine(request.workDirectory, "build-info.json");
            if (!File.Exists(path)) throw new BuildFailedException("本次构建信息缺失。");
            context.AddAdditionalPathToStreamingAssets(path, EmberBuildInfo.STREAMING_PATH);
            EmberBuildRunner.ActiveResult.actualOptions = context.BuildPlayerOptions.options;
            EmberSceneBuildProcessor.Begin(context.BuildPlayerOptions);
            EmberBuildRunner.ActiveResult.prepared = true;
        }
    }
}
