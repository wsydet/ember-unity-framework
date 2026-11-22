using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Ember.UPMManager.Editor.Tests
{
    public sealed class EmberFeatureSkillCapabilityTests
    {
        private static Type Resolve(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t != null);

        [Test]
        public void ActualApiCapabilityAndLegacyOverloadAgree()
        {
            CollectionAssert.IsEmpty(EmberAISkillCapabilities.Check("ui-feature-bind-v1"));
            var definition = new EmberAISkillInstaller.Definition { minimumFrameworkVersion = "0.27.0", requiredCapability = "ui-feature-bind-v1" };
            Assert.IsNull(EmberAISkillInstaller.Incompatibility(definition, "0.27.0", true));
            Assert.IsNotNull(EmberAISkillInstaller.Incompatibility(definition, "0.27.0", false));
            Assert.IsNotNull(EmberAISkillInstaller.Incompatibility(definition, "0.27.0", capability => false));
            definition.requiredCapability = "unknown";
            Assert.IsNotNull(EmberAISkillInstaller.Incompatibility(definition, "99.0.0", capability => true));
        }

        [TestCase("Ember.UIExtension.Editor.EUIBindingCodeGenUtility")]
        [TestCase("Ember.FeatureGate.EmberFeatureGate")]
        [TestCase("Ember.FeatureGate.EmberConditionSource`1")]
        [TestCase("Ember.FeatureGate.Integration.EmberFeatureGateModuleBase`1")]
        [TestCase("Ember.FeatureGate.Table.EmberFeatureTableAdapter")]
        [TestCase("Ember.FeatureGate.UI.EUIFeatureBindingScope")]
        [TestCase("Ember.FeatureGate.Editor.EmberFeatureGateSetup")]
        public void SameVersionMissingAnyRequiredLayerIsRejected(string missing)
        {
            Assert.IsNotEmpty(EmberAISkillCapabilities.Check("ui-feature-bind-v1", name => name == missing ? null : Resolve(name)));
        }

        [Test]
        public void WorkspaceSourceFixtureInstallsAndSecondInstallIsCurrent()
        {
            string root = Path.GetFullPath(Path.Combine("Library/EmberFeatureSkillCapabilityTests", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            TestContext.WriteLine("独立源码安装夹具：" + root);
            var packages = EmberAISkillInstaller.ReadCatalog(Path.GetFullPath(".agents/skills"));
            Assert.AreEqual(14, packages.Count);
            var package = packages.Single(p => p.Definition.id == "ember-ui-feature-bind");
            Assert.AreEqual("0.28.0", package.Definition.minimumFrameworkVersion);
            Assert.AreEqual("ui-feature-bind-v1", package.Definition.requiredCapability);
            Assert.IsNotNull(EmberAISkillInstaller.Incompatibility(package.Definition, "0.27.0", true));
            Assert.IsNull(EmberAISkillInstaller.Incompatibility(package.Definition, "0.28.0", true));
            Assert.IsNull(EmberAISkillInstaller.Incompatibility(package.Definition, "0.28.1", true));
            Assert.IsNotNull(EmberAISkillInstaller.Incompatibility(package.Definition, "0.28.0", false));
            var preview = EmberAISkillInstaller.Inspect(root, package);
            Assert.AreEqual(EmberAISkillInstaller.Status.Missing, preview.Status);
            EmberAISkillInstaller.Install(root, preview, "fixture://uncommitted-workspace-source", "local-test-only",
                "0123456789012345678901234567890123456789", false);
            Assert.AreEqual(EmberAISkillInstaller.Status.Current, EmberAISkillInstaller.Inspect(root, package).Status);
            Assert.AreEqual(File.ReadAllText(Path.Combine(package.Directory, "SKILL.md")), File.ReadAllText(Path.Combine(root, ".agents/skills/ember-ui-feature-bind/SKILL.md")));
            File.WriteAllText(Path.Combine(root, "fixture-notice.txt"), "Source fixture installer transaction only. The SHA is a test input, NOT a real sourceCommit, release, bundle or consumer installation. No bundle was created.\n");
        }
    }
}
