using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;

namespace Ember.BuildPipeline.Editor.Tests
{
    public sealed class EmberBuildPreflightTests
    {
        [Test]
        public void SceneReportAcceptsNativeSeparatorsOnlyForTheSameDestination()
        {
            const BuildTarget target = BuildTarget.StandaloneWindows64;
            const string reported = "G:/Build/dev/player/Player.exe";
            string native = reported.Replace('/', Path.DirectorySeparatorChar);
            EmberSceneBuildProcessor.ValidateDestination(target, native, target, reported);
            EmberSceneBuildProcessor.ValidateDestination(target, reported, target, native);
            Assert.Throws<UnityEditor.Build.BuildFailedException>(() =>
                EmberSceneBuildProcessor.ValidateDestination(target, native, BuildTarget.Android, reported));
            foreach (var changed in new[] { "G:/Build/other/player/Player.exe", "G:/Build/dev/player/Other.exe",
                "G:/Build/dev/player/player.exe", "Player.exe", "", null })
                Assert.Throws<UnityEditor.Build.BuildFailedException>(() =>
                    EmberSceneBuildProcessor.ValidateDestination(target, native, target, changed));
        }

        [Test]
        public void FrozenProfileAndSceneListRejectDrift()
        {
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            var path = profile ? AssetDatabase.GetAssetPath(profile) : "";
            var scenes = EmberBuildSceneRegistry.GetEffectiveScenes();
            var request = new EmberBuildRequest
            {
                target = EditorUserBuildSettings.activeBuildTarget, profilePath = path,
                profileFingerprint = profile ? EmberBuildStateStore.Fingerprint(path) : "",
                settingsFingerprint = EmberBuildStateStore.Fingerprint(EmberBuildStateStore.SettingsPath),
                bootstrap = EmberBuildRequest.Snapshot(),
                scenes = scenes.Where(s => s.enabled).Select(s => s.path).ToArray()
            };
            string Key(EditorBuildSettingsScene[] list) => string.Join("\n", list.Select(s => s.path + "|" + s.enabled));
            request.scenesFingerprint = Key(scenes);
            EmberBuildPreflight.Recheck(request, true);
            request.profilePath += ".changed";
            Assert.Throws<InvalidOperationException>(() => EmberBuildPreflight.Recheck(request, false));
            request.profilePath = path;
            request.scenesFingerprint = Key(scenes.Reverse().ToArray()) + "|changed";
            Assert.Throws<InvalidOperationException>(() => EmberBuildPreflight.Recheck(request, true));
            request.scenesFingerprint = Key(scenes);
            request.bootstrap += "|changed";
            Assert.Throws<UnityEditor.Build.BuildFailedException>(() => EmberBuildPreflight.Recheck(request, false));
            Assert.AreEqual(Key(scenes), Key(EmberBuildSceneRegistry.GetEffectiveScenes()));
        }

        [Test]
        public void ActualOptionsRequireExactFrozenOrderAndMembership()
        {
            var request = new EmberBuildRequest { target = BuildTarget.StandaloneWindows64, playerPath = "player",
                scenes = new[] { "root", "a", "b" }, options = BuildOptions.CompressWithLz4HC };
            var actual = new BuildPlayerOptions { target = request.target, locationPathName = request.playerPath, options = request.options };
            foreach (var paths in new[] { Array.Empty<string>(), new[] { "a", "root", "b" }, new[] { "root", "a" },
                new[] { "root", "b", "a" }, new[] { "root", "a", "b", "c" } })
            {
                actual.scenes = paths;
                Assert.Throws<UnityEditor.Build.BuildFailedException>(() => EmberBuildPlatform.ValidateActual(request, actual));
            }
        }

        [Test]
        public void RejectChangedBootstrapAfterFreeze()
        {
            var request = new EmberBuildRequest { bootstrap = EmberBuildRequest.Snapshot(), scenes = new[] { "Assets/Wrong.unity" } };
            Assert.Throws<InvalidOperationException>(() => request.CheckBootstrap());
            request.bootstrap += "changed";
            Assert.Throws<UnityEditor.Build.BuildFailedException>(() => request.CheckBootstrap());
        }

        [Test]
        public void ReleaseRejectsContradictoryAndActualDevelopmentOptions()
        {
            Assert.Throws<FormatException>(() => EmberBuildPlatform.Options(new EmberBuildSelection { buildType = EmberBuildType.Release, scriptDebugging = true }));
            var request = new EmberBuildRequest { target = BuildTarget.StandaloneWindows64, scenes = new[] { "a" }, playerPath = "player", options = BuildOptions.CompressWithLz4HC };
            var actual = new BuildPlayerOptions { target = request.target, scenes = request.scenes, locationPathName = request.playerPath, options = request.options | BuildOptions.Development };
            Assert.Throws<UnityEditor.Build.BuildFailedException>(() => EmberBuildPlatform.ValidateActual(request, actual));
            actual.options = request.options; EmberBuildPlatform.ValidateActual(request, actual);
            actual.scenes = new[] { "other" }; Assert.Throws<UnityEditor.Build.BuildFailedException>(() => EmberBuildPlatform.ValidateActual(request, actual));
        }

        [TestCase("UNITY_EDITOR")] [TestCase("DEVELOPMENT_BUILD")] [TestCase("UNITY_STANDALONE_WIN")]
        public void BuiltinSymbolInjectionIsRejected(string symbol) => Assert.Throws<FormatException>(() => EmberBuildPlatform.RejectReservedDefines("GAME_DEBUG;" + symbol));

        [Test]
        public void CustomDebugSymbolDoesNotDetermineType()
        { EmberBuildPlatform.RejectReservedDefines("GAME_DEBUG;ODIN_INSPECTOR"); Assert.That(EmberBuildPlatform.Options(new EmberBuildSelection { buildType = EmberBuildType.Release }) & EmberBuildPlatform.DEBUG_FLAGS, Is.EqualTo(BuildOptions.None)); }

        [Test]
        public void OutputAndAndroidBoundsAreChecked()
        {
            foreach (string path in new[] { ".", "..", "Assets/Builds", "Library/Builds", "ProjectSettings/out", "Packages/out", "Temp/out", ".git/out" })
                Assert.Throws<IOException>(() => EmberBuildPlatform.OutputRoot(path), path);
            Assert.DoesNotThrow(() => EmberBuildPlatform.OutputRoot("Builds/Ember"));
            EmberBuildPlatform.ValidateAndroid(99999, true); EmberBuildPlatform.ValidateAndroid(2100000000, false);
            Assert.Throws<FormatException>(() => EmberBuildPlatform.ValidateAndroid(100000, true));
        }
    }
}
