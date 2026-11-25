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
            var request = EmberBuildRunner.ActiveRequest;
            if (request == null) return;
            EmberBuildPlatform.ValidateActual(request, context.BuildPlayerOptions);
            string path = Path.Combine(request.workDirectory, "build-info.json");
            if (!File.Exists(path)) throw new BuildFailedException("本次构建信息缺失。");
            context.AddAdditionalPathToStreamingAssets(path, EmberBuildInfo.STREAMING_PATH);
            EmberBuildRunner.ActiveResult.actualOptions = context.BuildPlayerOptions.options;
            EmberBuildRunner.ActiveResult.prepared = true;
        }
    }
}
