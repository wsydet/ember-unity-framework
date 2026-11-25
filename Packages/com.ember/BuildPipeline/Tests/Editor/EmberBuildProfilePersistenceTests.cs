using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Ember.BuildPipeline.Editor.Tests
{
    public sealed class EmberBuildProfilePersistenceTests
    {
        private sealed class Fixture : IDisposable
        {
            internal readonly BuildProfile original, profile;
            internal readonly string path, root;
            private readonly string _originalVersion;
            internal Fixture(bool playerOverride)
            {
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) Assert.Ignore("Never switch platform in this fixture.");
                original = BuildProfile.GetActiveBuildProfile();
                _originalVersion = PlayerSettings.bundleVersion;
                if (original && EditorUtility.IsDirty(original)) Assert.Ignore("Preserve user Profile draft.");
                root = Path.Combine(EmberBuildStateStore.WorkRoot, "i2-test-" + Guid.NewGuid().ToString("N"));
                profile = BuildProfile.CreateBuildProfile(BuildProfile.GetInstalledPlatformModules().First(p => p.displayName == "Windows").platformGuid,
                    "EmberBuildI2-" + Guid.NewGuid().ToString("N"));
                path = AssetDatabase.GetAssetPath(profile); BuildProfile.SetActiveBuildProfile(profile);
                if (playerOverride)
                {
                    // Test fixture only: Unity 6000.5 has no public override factory. Use its real editor factory, never private field writes.
                    typeof(BuildProfile).GetMethod("CreatePlayerSettingsFromGlobal", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(profile, null);
                }
                AssetDatabase.SaveAssetIfDirty(profile);
            }

            internal EmberBuildTransaction Snapshot(bool pending = false)
            {
                string attempt = Guid.NewGuid().ToString("N");
                string work = pending ? Path.Combine(EmberBuildStateStore.WorkRoot, "attempts", attempt) : Path.Combine(root, attempt);
                var request = EmberBuildRequest.Freeze(new EmberBuildSettings { appVersion = "1.2.3" }, new EmberBuildSelection(), 17, attempt, work);
                return EmberBuildTransaction.Snapshot(request, new EmberBuildResult { request = request, resultPath = Path.Combine(work, "result.json") });
            }

            public void Dispose()
            {
                BuildProfile.SetActiveBuildProfile(original);
                if (PlayerSettings.bundleVersion != _originalVersion) PlayerSettings.bundleVersion = _originalVersion;
                AssetDatabase.DeleteAsset(path);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [TestCase(false)] [TestCase(true)]
        public void AppliedProfileSaveRestoresDiskMemoryAndDirty(bool playerOverride)
        {
            using var fixture = new Fixture(playerOverride);
            var transaction = fixture.Snapshot();
            string originalVersion = PlayerSettings.bundleVersion;
            bool profileDirty = EditorUtility.IsDirty(fixture.profile);
            var player = fixture.profile.GetComponent<PlayerSettings>(); bool playerDirty = EditorUtility.IsDirty(player);
            transaction.Apply(); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            Assert.That(EmberBuildStateStore.Fingerprint(fixture.path), Is.Not.EqualTo(transaction.Journal.profileFileFingerprint));
            Assert.That(transaction.Restore(), Is.Empty);
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(originalVersion));
            Assert.That(EditorUtility.IsDirty(fixture.profile), Is.EqualTo(profileDirty));
            if (playerOverride) Assert.That(EditorUtility.IsDirty(player), Is.EqualTo(playerDirty));
            AssetDatabase.ImportAsset(fixture.path, ImportAssetOptions.ForceUpdate); // only this owned fixture, not a broad refresh
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(originalVersion));
            Assert.That(transaction.Restore(), Is.Empty, "Repeated restoration after re-import must be idempotent");
            transaction.Complete();
        }

        [TestCase(false)] [TestCase(true)]
        public void NamedRecoveryReadsPersistedJournalAfterAppliedSave(bool playerOverride)
        {
            using var fixture = new Fixture(playerOverride);
            var transaction = fixture.Snapshot(true); string path = Path.Combine(transaction.Journal.result.request.workDirectory, "journal.json");
            string originalVersion = PlayerSettings.bundleVersion;
            transaction.Apply(); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            AssetDatabase.ImportAsset(fixture.path, ImportAssetOptions.ForceUpdate);
            // No transaction instance is supplied to Recover; all ownership, values and invariant hashes come from disk.
            EmberBuildTransaction.Recover(path);
            Assert.That(File.Exists(path), Is.False); Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(originalVersion));
            Assert.That(EditorUtility.IsDirty(fixture.profile), Is.False);
            var result = JsonUtility.FromJson<EmberBuildResult>(File.ReadAllText(transaction.Journal.result.resultPath));
            Assert.That(result.status, Is.EqualTo("Failed")); Assert.That(result.playerResult, Is.EqualTo("NotExecuted"));
            Assert.That(result.committedBuildNo, Is.EqualTo(0));
            Directory.Delete(transaction.Journal.result.request.workDirectory, true);
        }

        [TestCase(false)] [TestCase(true)]
        public void ExtraProfileChangeIsPreservedAndBlocksSave(bool diskOnly)
        {
            using var fixture = new Fixture(true);
            var transaction = fixture.Snapshot(); transaction.Apply(); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            if (diskOnly)
            {
                string text = File.ReadAllText(fixture.path);
                Assert.That(text.Contains("m_OverrideGlobalSceneList: 0"), Is.True);
                File.WriteAllText(fixture.path, text.Replace("m_OverrideGlobalSceneList: 0", "m_OverrideGlobalSceneList: 1"));
            }
            else fixture.profile.overrideGlobalScenes = !fixture.profile.overrideGlobalScenes;
            string before = EmberBuildStateStore.Fingerprint(fixture.path);
            Assert.That(transaction.Restore(), Is.Not.Empty);
            Assert.That(EmberBuildStateStore.Fingerprint(fixture.path), Is.EqualTo(before));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo("1.2.3"), "Reject before any overwrite of a conflicted Profile");
        }

        [TestCase(false)] [TestCase(true)]
        public void PlayerOverrideThirdValueOrExtraContentIsPreserved(bool extraContent)
        {
            using var fixture = new Fixture(true);
            var transaction = fixture.Snapshot(); transaction.Apply(); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            if (extraContent) PlayerSettings.companyName = "I2 external extra content"; else PlayerSettings.bundleVersion = "9.8.7";
            AssetDatabase.SaveAssetIfDirty(fixture.profile);
            string before = EmberBuildStateStore.Fingerprint(fixture.path);
            Assert.That(transaction.Restore(), Is.Not.Empty);
            Assert.That(EmberBuildStateStore.Fingerprint(fixture.path), Is.EqualTo(before));
            if (extraContent) Assert.That(PlayerSettings.companyName, Is.EqualTo("I2 external extra content"));
            else Assert.That(PlayerSettings.bundleVersion, Is.EqualTo("9.8.7"));
        }

        [Test]
        public void ExtraRawDiskContentCannotBeErasedByRestorationSave()
        {
            using var fixture = new Fixture(true);
            var transaction = fixture.Snapshot(); transaction.Apply(); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            File.AppendAllText(fixture.path, "\n# I2 external note\n");
            string before = EmberBuildStateStore.Fingerprint(fixture.path);
            Assert.That(transaction.Restore(), Is.Not.Empty);
            Assert.That(EmberBuildStateStore.Fingerprint(fixture.path), Is.EqualTo(before));
        }

        [Test]
        public void NonEmptyDefinesDerivedCacheDoesNotConflict()
        {
            using var fixture = new Fixture(true);
            fixture.profile.scriptingDefines = new[] { "EMBER_I2_EXISTING_DEFINE" };
            EditorUtility.SetDirty(fixture.profile); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            var transaction = fixture.Snapshot(); transaction.Apply(); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            Assert.That(transaction.Restore(), Is.Empty);
            Assert.That(fixture.profile.scriptingDefines, Is.EqualTo(new[] { "EMBER_I2_EXISTING_DEFINE" }));
            transaction.Complete();
        }

        [Test]
        public void ExtraScriptingDefineIsPreserved()
        {
            using var fixture = new Fixture(true);
            var transaction = fixture.Snapshot(); transaction.Apply(); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            fixture.profile.scriptingDefines = new[] { "EMBER_I2_EXTERNAL_DEFINE" };
            EditorUtility.SetDirty(fixture.profile); AssetDatabase.SaveAssetIfDirty(fixture.profile);
            string before = EmberBuildStateStore.Fingerprint(fixture.path);
            Assert.That(transaction.Restore(), Is.Not.Empty);
            Assert.That(EmberBuildStateStore.Fingerprint(fixture.path), Is.EqualTo(before));
            Assert.That(fixture.profile.scriptingDefines, Is.EqualTo(new[] { "EMBER_I2_EXTERNAL_DEFINE" }));
        }

        private sealed class SavingExecutor : IEmberPlayerExecutor
        {
            public void Validate(EmberBuildRequest request) => Directory.CreateDirectory(Path.GetDirectoryName(request.playerPath));
            public EmberPlayerOutcome Execute(EmberBuildRequest request)
            {
                AssetDatabase.SaveAssetIfDirty(BuildProfile.GetActiveBuildProfile());
                File.WriteAllText(request.playerPath, "simulated I2 Player"); EmberBuildRunner.ActiveResult.prepared = true;
                return new EmberPlayerOutcome { result = BuildResult.Succeeded, options = request.options };
            }
        }

        [Test]
        public void RunnerCommitsOnceAfterLegalProfileSave()
        {
            using var fixture = new Fixture(true);
            string state = Path.Combine(fixture.root, "state.json");
            string output = Path.Combine(EmberBuildStateStore.ProjectRoot, ".utmp/build-pipeline-tests", Path.GetFileName(fixture.root));
            try
            {
                var result = EmberBuildRunner.RunWithExecutor(new EmberBuildSettings { appVersion = "1.2.3" },
                    new EmberBuildSelection { outputRoot = output }, new SavingExecutor(), default, state, fixture.root);
                Assert.That(result.status, Is.EqualTo("Succeeded"), string.Join("\n", result.errors.Concat(result.restorationErrors)));
                Assert.That(result.recoveryRequired, Is.False); Assert.That(EmberBuildStateStore.LoadState(state).lastSuccessfulBuildNo, Is.EqualTo(1));
                Assert.That(EditorUtility.IsDirty(fixture.profile), Is.False);
            }
            finally { if (Directory.Exists(output)) Directory.Delete(output, true); }
        }
    }
}
