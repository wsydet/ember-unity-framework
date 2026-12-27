using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace Ember.BuildPipeline.Editor
{
    /// <summary>冻结的请求；对外只交付 JSON 副本，不暴露 Runner 的可变实例。</summary>
    [Serializable]
    internal sealed class EmberBuildRequest
    {
        public string attemptId, startedUtc, origin = "Ember";
        public EmberBuildInfoData info;
        public BuildTarget target;
        public int subtarget;
        public string profileGuid, profilePath, profileFingerprint, settingsFingerprint, scenesFingerprint, source;
        public string[] scenes;
        internal string bootstrap;
        [System.NonSerialized] internal EmberBuildSceneRegistry.BuildProof proof;
        internal static string Snapshot()
        {
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            return EmberSceneModeService.Context() + "|" + EmberSceneModeService.BuildSignature + "|" + (profile ? UnityEditor.AssetDatabase.GetAssetPath(profile) + "|" + UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(profile)) + "|" + profile.overrideGlobalScenes : "global")
                + "|" + EmberBuildSceneRegistry.Fingerprint(EmberBuildSceneRegistry.ResolveBootstrap())
                + "|" + string.Join(",", EmberBuildSceneRegistry.GetEffectiveScenes().Select(s => s.guid + ":" + s.enabled));
        }

        internal void CheckBootstrap()
        {
            CheckSnapshot();
            EmberBuildSceneRegistry.ValidateActualScenes(scenes);
            EmberSceneModeService.ValidateRequest(scenes,(options & BuildOptions.Development) != 0);
        }

        [NonSerialized] private string execution;
        private string ExecutionKey() => string.Join("\n",target,subtarget,options,playerPath,string.Join("\n",scenes));

        internal void CheckSnapshot()
        {
            if (bootstrap != Snapshot() || execution != null && execution != ExecutionKey()) throw new UnityEditor.Build.BuildFailedException("构建配置或启动场景已变化。");
        }
        public string outputDirectory, playerPath, workDirectory;
        public bool appBundle, scriptDebugging, profiler, deepProfiling;
        public BuildOptions options;

        internal static EmberBuildRequest Freeze(EmberBuildSettings settings, EmberBuildSelection selection, int buildNo, string attempt, string work)
        {
            settings.Validate();
            var environment = settings.environments.SingleOrDefault(e => e.id == selection.environmentId)
                ?? throw new FormatException("选中环境已失效：" + selection.environmentId);
            if (!Enum.IsDefined(typeof(EmberBuildType), selection.buildType)) throw new FormatException("未知 Build Type。");
            var profile = BuildProfile.GetActiveBuildProfile();
            var scenes = EmberBuildSceneRegistry.GetEffectiveScenes().Where(s => s.enabled).Select(s => s.path).ToArray();
            var request = new EmberBuildRequest
            {
                attemptId = attempt, startedUtc = DateTime.UtcNow.ToString("O"), target = selection.target,
                subtarget = selection.target == BuildTarget.StandaloneWindows64 ? (int)StandaloneBuildSubtarget.Player : 0,
                profilePath = profile ? AssetDatabase.GetAssetPath(profile) : "",
                source = profile && profile.overrideGlobalScenes ? "BuildProfile" : "Global",
                bootstrap = Snapshot(), scenes = scenes, workDirectory = work, appBundle = selection.appBundle,
                scriptDebugging = selection.scriptDebugging, profiler = selection.profiler, deepProfiling = selection.deepProfiling,
                settingsFingerprint = EmberBuildStateStore.Fingerprint(EmberBuildStateStore.SettingsPath),
                info = new EmberBuildInfoData
                {
                    attemptId = attempt, environmentId = environment.id, environmentName = environment.displayName.Trim(),
                    parameters = environment.parameters.Select(p => new EmberBuildParameter { key = p.key, value = p.value }).ToArray(),
                    buildType = selection.buildType, appVersion = settings.appVersion, resourceRevision = settings.resourceRevision,
                    resourceVersion = settings.ResourceVersion, buildNo = buildNo, platform = selection.target.ToString(),
                    buildUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion,
                    emberVersion = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(EmberBuildRunner).Assembly)?.version
                }
            };
            request.profileGuid = string.IsNullOrEmpty(request.profilePath) ? "" : AssetDatabase.AssetPathToGUID(request.profilePath);
            request.info.profileGuid = request.profileGuid;
            request.profileFingerprint = string.IsNullOrEmpty(request.profilePath) ? "missing" : EmberBuildStateStore.Fingerprint(request.profilePath);
            request.scenesFingerprint = string.Join("\n", EmberBuildSceneRegistry.GetEffectiveScenes().Select(s => s.path + "|" + s.enabled));
            request.options = EmberBuildPlatform.Options(selection);
            string root = EmberBuildPlatform.OutputRoot(string.IsNullOrWhiteSpace(selection.outputRoot) ? settings.outputRoot : selection.outputRoot);
            request.outputDirectory = Path.Combine(root, request.target.ToString(), environment.id, selection.buildType.ToString(), settings.ResourceVersion + "-b" + buildNo + "-" + attempt);
            request.playerPath = Path.Combine(request.outputDirectory, "player", selection.target == BuildTarget.Android ? "player." + (selection.appBundle ? "aab" : "apk") : "Player.exe");
            request.execution = request.ExecutionKey();
            return request;
        }
    }

    [Serializable]
    internal sealed class EmberBuildSelection
    {
        public string environmentId = "dev", outputRoot;
        public EmberBuildType buildType;
        public BuildTarget target = BuildTarget.StandaloneWindows64;
        public bool appBundle, scriptDebugging, profiler, deepProfiling;
    }

    [Serializable]
    internal sealed class EmberBuildResult
    {
        public EmberBuildRequest request;
        public string rawInput, status = "Failed", playerResult = "NotExecuted", startedUtc, endedUtc, resultPath;
        public int previousBuildNo, committedBuildNo;
        public bool recoveryRequired, artifactVerified, prepared;
        public BuildOptions actualOptions;
        public string[] errors = Array.Empty<string>(), restorationErrors = Array.Empty<string>();
        public string recordingWarning;
        public string[] stages;
        public double playerSeconds;
        public ulong totalSize;
        public EmberBuildPlayerStep[] playerSteps;
    }

    [Serializable]
    internal sealed class EmberBuildPlayerStep
    {
        public string name;
        public double seconds;
        public string[] errors;
    }
}
