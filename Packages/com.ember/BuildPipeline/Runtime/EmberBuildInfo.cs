using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Ember.Basic;
using UnityEngine;
using UnityEngine.Networking;

namespace Ember.BuildPipeline
{
    public enum EmberBuildType { Dev, Release }

    [Serializable]
    public sealed class EmberBuildParameter { public string key, value; }

    /// <summary>产物信息，不表示构建成功；以外部权威构建结果为准。</summary>
    [Serializable]
    public sealed class EmberBuildInfoData
    {
        public int schemaVersion = 1;
        public string attemptId, environmentId, environmentName;
        public EmberBuildParameter[] parameters;
        public EmberBuildType buildType;
        public string appVersion, resourceVersion;
        public int resourceRevision, buildNo;
        public string platform, profileGuid, buildUtc, unityVersion, emberVersion;
    }

    public sealed class EmberBuildInfoLoadResult
    {
        public EmberBuildInfoData Data { get; internal set; }
        public string Error { get; internal set; }
        public bool IsAvailable => Data != null;
    }

    public static class EmberBuildInfo
    {
        public const string STREAMING_PATH = "Ember/build-info.json";

        /// <summary>显式读取安装包；原生入口未附信息时返回缺失状态。</summary>
        [HasGC]
        public static async UniTask<EmberBuildInfoLoadResult> LoadAsync(CancellationToken cancellationToken = default)
        {
            string path = Application.streamingAssetsPath.TrimEnd('/') + "/" + STREAMING_PATH;
            if (!path.Contains("://")) path = new Uri(path).AbsoluteUri;
            using var request = UnityWebRequest.Get(path);
            try
            {
                await request.SendWebRequest().ToUniTask(cancellationToken: cancellationToken);
                var data = JsonUtility.FromJson<EmberBuildInfoData>(request.downloadHandler.text);
                if (data == null || data.schemaVersion != 1 || string.IsNullOrEmpty(data.attemptId) ||
                    string.IsNullOrEmpty(data.environmentId) || data.buildNo <= 0 ||
                    !Enum.IsDefined(typeof(EmberBuildType), data.buildType) || data.resourceRevision < 0 ||
                    data.resourceVersion != data.appVersion + "." + data.resourceRevision)
                    throw new FormatException("Invalid Ember build information schema/content.");
                return new EmberBuildInfoLoadResult { Data = data };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { return new EmberBuildInfoLoadResult { Error = "Metadata unavailable/source=UnityNative or invalid: " + error.Message }; }
        }
    }
}
