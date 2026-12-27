using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.BuildPipeline.Editor
{
    internal static class EmberBuildPreflight
    {
        internal static void Validate(EmberBuildRequest request, bool createOutput = true)
        {
            if (!EmberExtensionProject.IsEnabled("ember.core")) throw new InvalidOperationException("当前正式身份未启用有效 Core。");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || UnityEditor.BuildPipeline.isBuildingPlayer)
                throw new InvalidOperationException("Editor 正在 Play、编译、导入或构建。");
            if (request.target != BuildTarget.StandaloneWindows64 && request.target != BuildTarget.Android) throw new NotSupportedException("首版仅支持 Windows64 Player 和 Android APK/AAB。");
            if (request.target != EditorUserBuildSettings.activeBuildTarget) throw new InvalidOperationException("请在 Unity Build Profiles 显式切换目标并完成编译后重试。");
            if (!UnityEditor.BuildPipeline.IsBuildTargetSupported(UnityEditor.BuildPipeline.GetBuildTargetGroup(request.target), request.target)) throw new NotSupportedException("未安装目标模块。");
            if (request.target == BuildTarget.StandaloneWindows64 && EditorUserBuildSettings.standaloneBuildSubtarget != StandaloneBuildSubtarget.Player) throw new NotSupportedException("不支持 Server 子目标。");
            var profile = BuildProfile.GetActiveBuildProfile();
            EmberBuildProfileInspector.ValidateSingleTarget(profile, request.target);
            EmberBuildProfileInspector.ValidateCompression(profile, request.info.buildType);
            if (EditorUserBuildSettings.buildScriptsOnly || EditorUserBuildSettings.symlinkSources ||
                (request.info.buildType == EmberBuildType.Dev && EditorUserBuildSettings.buildWithCodeCoverage))
                throw new NotSupportedException("请先在 Unity 关闭 Build Scripts Only、Symlink Sources 和 Code Coverage；首版不支持这些附加 options。");
            if (profile && (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(profile)) || EditorUtility.IsDirty(profile))) throw new InvalidOperationException("活动 Profile 未保存；请先显式保存。");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("存在未保存场景；本工具不会自动保存。");
            string[] errors = EmberBuildSceneRegistry.ValidateEffectiveScenes(null);
            if (errors.Length != 0) throw new InvalidOperationException(string.Join("\n", errors));
            if (request.scenes.Length == 0) throw new InvalidOperationException("有效场景为空。");
            string defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(UnityEditor.BuildPipeline.GetBuildTargetGroup(request.target)));
            EmberBuildPlatform.RejectReservedDefines(defines);
            if (profile) EmberBuildPlatform.RejectReservedDefines(string.Join(";", profile.scriptingDefines));
            if (File.Exists(Path.Combine(Application.streamingAssetsPath, EmberBuildInfo.STREAMING_PATH))) throw new IOException("StreamingAssets 的 Ember/build-info.json 已存在，拒绝覆盖。");
            if (request.target == BuildTarget.Android)
            {
                EmberBuildPlatform.ValidateAndroid(request.info.buildNo, PlayerSettings.Android.buildApkPerCpuArchitecture);
                if (EditorUserBuildSettings.exportAsGoogleAndroidProject || PlayerSettings.Android.splitApplicationBinary)
                    throw new NotSupportedException("首版不支持 Export Gradle Project / Split Application Binary。");
            }
            Recheck(request, true);
            if (Directory.Exists(request.outputDirectory) || File.Exists(request.outputDirectory)) throw new IOException("本次私有产物目录已存在。");
            if (createOutput) Directory.CreateDirectory(Path.GetDirectoryName(request.playerPath));
        }

        internal static void Recheck(EmberBuildRequest request, bool checkProfileFile)
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            string path = profile ? AssetDatabase.GetAssetPath(profile) : "";
            request.CheckBootstrap();
            if (path != request.profilePath || EditorUserBuildSettings.activeBuildTarget != request.target ||
                EmberBuildStateStore.Fingerprint(EmberBuildStateStore.SettingsPath) != request.settingsFingerprint ||
                string.Join("\n", EmberBuildSceneRegistry.GetEffectiveScenes().Select(s => s.path + "|" + s.enabled)) != request.scenesFingerprint ||
                (checkProfileFile && profile && EmberBuildStateStore.Fingerprint(path) != request.profileFingerprint))
                throw new InvalidOperationException("配置、Profile、目标或场景在冻结后变化，构建已拒绝。");
        }
    }
}
