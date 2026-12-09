using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.BuildPipeline.Editor.Tests
{
    public sealed class EmberBuildConfigurationTests
    {
        [TestCase("0.0.0", 0, "0.0.0.0")]
        [TestCase("1.2.3", 4, "1.2.3.4")]
        [TestCase("65535.65535.65535", int.MaxValue, "65535.65535.65535.2147483647")]
        public void VersionHasIndependentResourceRevision(string version, int revision, string expected)
        { var settings = new EmberBuildSettings { appVersion = version, resourceRevision = revision }; settings.Validate(); Assert.That(settings.ResourceVersion, Is.EqualTo(expected)); }

        [TestCase("1.2", 0)] [TestCase("1.2.3.4", 0)] [TestCase("01.2.3", 0)] [TestCase("1.2.65536", 0)]
        [TestCase(" 1.2.3", 0)] [TestCase("1.2.3", -1)] [TestCase("+1.2.3", 0)]
        public void InvalidVersionsAreRejected(string version, int revision) => Assert.Throws<FormatException>(() => EmberBuildSettings.ValidateVersion(version, revision));

        [TestCase("dev", EmberBuildType.Dev)] [TestCase("dev", EmberBuildType.Release)]
        [TestCase("prod", EmberBuildType.Dev)] [TestCase("prod", EmberBuildType.Release)]
        public void EnvironmentTypeMatrixRoundTrips(string environment, EmberBuildType type)
        {
            var settings = new EmberBuildSettings { appVersion = "1.2.3", resourceRevision = 4 };
            settings.environments.Add(new EmberBuildEnvironment { id = "prod", displayName = "Production" });
            settings.environments[1].parameters.Add(new EmberBuildParameter { key = "region", value = "test" });
            settings = JsonUtility.FromJson<EmberBuildSettings>(JsonUtility.ToJson(settings)); settings.Validate();
            var selection = new EmberBuildSelection { environmentId = environment, buildType = type, target = EditorUserBuildSettings.activeBuildTarget };
            var request = EmberBuildRequest.Freeze(settings, selection, 7, "test", "test");
            Assert.That(request.info.environmentId, Is.EqualTo(environment)); Assert.That(request.info.buildType, Is.EqualTo(type));
            Assert.That(request.info.resourceVersion, Is.EqualTo("1.2.3.4")); Assert.That(request.info.buildNo, Is.EqualTo(7));
            Assert.That((request.options & BuildOptions.Development) != 0, Is.EqualTo(type == EmberBuildType.Dev));
            if (environment == "prod") Assert.That(request.info.parameters[0].value, Is.EqualTo("test"));
            Assert.That(EmberDevelopmentPolicy.IsEnabled, Is.True, "Editor remains enabled even with Release selected");
        }

        [Test]
        public void EnvironmentFailuresAreExplicit()
        {
            var settings = new EmberBuildSettings(); settings.environments.Add(new EmberBuildEnvironment());
            Assert.Throws<FormatException>(settings.Validate);
            settings.environments[1].id = "BAD"; Assert.Throws<FormatException>(settings.Validate);
            settings.environments[1].id = "prod"; settings.defaultEnvironmentId = "removed"; Assert.Throws<FormatException>(settings.Validate);
            settings.defaultEnvironmentId = "dev"; settings.environments.RemoveAt(0); Assert.Throws<FormatException>(settings.Validate);
        }

        [Test]
        public void SharedEnvironmentConfigurationSavesAndReloadsWithoutEnumChanges()
        {
            string path = Path.Combine(EmberBuildStateStore.WorkRoot, "test-config-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var settings = new EmberBuildSettings { defaultEnvironmentId = "prod", defaultBuildType = EmberBuildType.Release, appVersion = "1.2.3", resourceRevision = 4 };
                settings.environments.Add(new EmberBuildEnvironment { id = "prod", displayName = "Production" });
                settings.environments[1].parameters.Add(new EmberBuildParameter { key = "region", value = "test" });
                EmberBuildStateStore.Write(path, settings, "missing");
                var loaded = EmberBuildStateStore.Read<EmberBuildSettings>(path); loaded.Validate();
                Assert.That(loaded.environments[1].id, Is.EqualTo("prod")); Assert.That(loaded.environments[1].parameters[0].value, Is.EqualTo("test"));
                Assert.That(loaded.defaultBuildType, Is.EqualTo(EmberBuildType.Release)); Assert.That(loaded.ResourceVersion, Is.EqualTo("1.2.3.4"));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void StateAtomicReplacementRejectsExternalDrift()
        {
            string root = Path.Combine(EmberBuildStateStore.WorkRoot, "test-state-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            string path = Path.Combine(root, "state.json");
            try
            {
                EmberBuildStateStore.Write(path, new EmberBuildState(), "missing");
                string expected = EmberBuildStateStore.Fingerprint(path);
                File.WriteAllText(path, "external");
                Assert.Throws<IOException>(() => EmberBuildStateStore.Write(path, new EmberBuildState { lastSuccessfulBuildNo = 3 }, expected));
                Assert.That(File.ReadAllText(path), Is.EqualTo("external"));
                Assert.Throws<OverflowException>(() => EmberBuildStateStore.Next(new EmberBuildState { lastSuccessfulBuildNo = 2100000000 }));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void RepeatedGuardedAtomicWritesReadBackExactly()
        {
            string root = Path.Combine(EmberBuildStateStore.WorkRoot, "test-atomic-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            string path = Path.Combine(root, "state.json");
            try
            {
                for (int i = 0; i < 40; i++)
                {
                    EmberBuildStateStore.Write(path, new EmberBuildState { lastSuccessfulBuildNo = i }, EmberBuildStateStore.Fingerprint(path));
                    Assert.That(EmberBuildStateStore.LoadState(path).lastSuccessfulBuildNo, Is.EqualTo(i));
                }
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("{}")]
        [TestCase("{\"schemaVersion\":1}")]
        [TestCase("{\"schemaVersion\":2,\"lastSuccessfulBuildNo\":9}")]
        [TestCase("{\"schemaVersion\":1,\"lastSuccessfulBuildNo\":\"9\"}")]
        public void IncompleteStateCannotSilentlyResetNumber(string text)
        {
            string root = Path.Combine(EmberBuildStateStore.WorkRoot, "test-invalid-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "state.json");
            try { File.WriteAllText(path, text); Assert.Throws<FormatException>(() => EmberBuildStateStore.LoadState(path)); Assert.That(File.ReadAllText(path), Is.EqualTo(text)); }
            finally { Directory.Delete(root, true); }
        }
    }
}
