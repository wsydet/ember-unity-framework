using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace Ember.BuildPipeline.Editor.Tests
{
    public sealed class EmberBuildProfileIntegrationTests
    {
        [Test]
        public void AndroidVersionCodeAndAabFieldsRestoreWithoutPlatformSwitch()
        {
            var originalTarget = EditorUserBuildSettings.activeBuildTarget;
            var profile = BuildProfile.GetActiveBuildProfile();
            string root = Path.Combine(EmberBuildStateStore.WorkRoot, "test-android-" + Guid.NewGuid().ToString("N"));
            var result = new EmberBuildResult { resultPath = Path.Combine(root, "result.json") };
            var journal = new EmberBuildJournal { project = EmberBuildStateStore.ProjectRoot, target = originalTarget.ToString(),
                profilePath = profile ? AssetDatabase.GetAssetPath(profile) : "", result = result };
            journal.profileGuid = string.IsNullOrEmpty(journal.profilePath) ? "" : AssetDatabase.AssetPathToGUID(journal.profilePath);
            var transaction = new EmberBuildTransaction(Path.Combine(root, "journal.json"), journal, new EmberUnityBuildFields());
            int originalCode = PlayerSettings.Android.bundleVersionCode; bool originalBundle = EditorUserBuildSettings.buildAppBundle;
            transaction.Add("androidCode", (originalCode == 17 ? 18 : 17).ToString());
            transaction.Add("appBundle", (!originalBundle).ToString()); transaction.Save();
            try
            {
                transaction.Apply();
                Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(originalCode == 17 ? 18 : 17));
                Assert.That(EditorUserBuildSettings.buildAppBundle, Is.EqualTo(!originalBundle));
            }
            finally
            {
                Assert.That(transaction.Restore(), Is.Empty, "Preserve journal on failed restoration: " + root);
                Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(originalCode));
                Assert.That(EditorUserBuildSettings.buildAppBundle, Is.EqualTo(originalBundle));
                Assert.That(EditorUserBuildSettings.activeBuildTarget, Is.EqualTo(originalTarget));
                transaction.Complete(); Directory.Delete(root, true);
            }
        }

        [Test]
        public void GlobalAndIndependentProfileProjectAndRestoreTemporaryFields()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) Assert.Ignore("Fixture never switches platform.");
            var original = BuildProfile.GetActiveBuildProfile();
            if (original && EditorUtility.IsDirty(original)) Assert.Ignore("Preserve dirty user Profile.");
            var windows = BuildProfile.GetInstalledPlatformModules().First(p => p.displayName == "Windows");
            string root = Path.Combine(EmberBuildStateStore.WorkRoot, "test-profile-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            BuildProfile fixture = null;
            string fixturePath = null;
            string globalScenes = JsonUtility.ToJson(new SceneList { scenes = EditorBuildSettings.globalScenes.Select(s => s.path + "|" + s.enabled).ToArray() });
            try
            {
                BuildProfile.SetActiveBuildProfile(null);
                Exercise(root, "global");
                fixture = BuildProfile.CreateBuildProfile(windows.platformGuid, "EmberBuildI1-" + Guid.NewGuid().ToString("N"));
                Assert.That(fixture, Is.Not.Null);
                fixturePath = AssetDatabase.GetAssetPath(fixture);
                fixture.overrideGlobalScenes = true;
                fixture.scenes = EditorBuildSettings.globalScenes.Select(s => new EditorBuildSettingsScene(s.path, s.enabled)).ToArray();
                // Player/Quality override creation is not public in Unity 6000.5.
                // This short fixture covers platform fields and scenes; override execution stays in P4.
                EditorUtility.SetDirty(fixture); AssetDatabase.SaveAssetIfDirty(fixture);
                BuildProfile.SetActiveBuildProfile(fixture);
                Assert.That(BuildProfile.GetActiveBuildProfile(), Is.SameAs(fixture));
                EmberBuildProfileInspector.ValidateSingleTarget(fixture, BuildTarget.StandaloneWindows64);
                // A default fixture may use a different compression. Both acceptance and explicit alignment failure must be clean (no Unity pptr error).
                try { EmberBuildProfileInspector.ValidateCompression(fixture, EmberBuildType.Dev); }
                catch (NotSupportedException error) { StringAssert.Contains("Compression", error.Message); }
                Assert.That(EmberBuildSceneRegistry.GetEffectiveScenes().Select(s => s.path), Is.EqualTo(fixture.scenes.Select(s => s.path)));
                Exercise(root, "profile");
                fixture.overrideGlobalScenes = false;
                Assert.That(EmberBuildSceneRegistry.GetEffectiveScenes().Select(s => s.path), Is.EqualTo(EditorBuildSettings.globalScenes.Select(s => s.path)));
            }
            finally
            {
                BuildProfile.SetActiveBuildProfile(original);
                if (!string.IsNullOrEmpty(fixturePath)) AssetDatabase.DeleteAsset(fixturePath);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
            Assert.That(BuildProfile.GetActiveBuildProfile(), Is.SameAs(original));
            Assert.That(JsonUtility.ToJson(new SceneList { scenes = EditorBuildSettings.globalScenes.Select(s => s.path + "|" + s.enabled).ToArray() }), Is.EqualTo(globalScenes));
        }

        private static void Exercise(string root, string name)
        {
            var activeProfile = BuildProfile.GetActiveBuildProfile();
            bool wasDirty = activeProfile && EditorUtility.IsDirty(activeProfile);
            foreach (var type in new[] { EmberBuildType.Dev, EmberBuildType.Release })
            {
                var request = EmberBuildRequest.Freeze(new EmberBuildSettings { appVersion = "1.2.3" },
                    new EmberBuildSelection { buildType = type, scriptDebugging = type == EmberBuildType.Dev, profiler = type == EmberBuildType.Dev },
                    17, Guid.NewGuid().ToString("N"), Path.Combine(root, name + type));
                var transaction = EmberBuildTransaction.Snapshot(request, new EmberBuildResult { request = request });
                var originals = transaction.Journal.fields.Select(f => f.original).ToArray();
                try
                {
                    transaction.Apply();
                    Assert.That(PlayerSettings.bundleVersion, Is.EqualTo("1.2.3"));
                    Assert.That(EditorUserBuildSettings.development, Is.EqualTo(type == EmberBuildType.Dev));
                    Assert.That(EditorUserBuildSettings.allowDebugging, Is.EqualTo(type == EmberBuildType.Dev));
                    Assert.That(EditorUserBuildSettings.waitForManagedDebugger, Is.False);
                }
                finally
                {
                    Assert.That(transaction.Restore(), Is.Empty);
                    var fields = new EmberUnityBuildFields();
                    Assert.That(transaction.Journal.fields.Select(f => fields.Read(f.name)), Is.EqualTo(originals));
                    transaction.Complete();
                    if (activeProfile) Assert.That(EditorUtility.IsDirty(activeProfile), Is.EqualTo(wasDirty), "Restore original Profile dirty state only after full content guard");
                }
            }
        }

        [Serializable] private sealed class SceneList { public string[] scenes; }
    }
}
