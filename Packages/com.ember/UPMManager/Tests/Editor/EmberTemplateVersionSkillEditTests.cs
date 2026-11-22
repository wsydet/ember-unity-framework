// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Ember.UPMManager.Editor.Tests
{
    public sealed class EmberTemplateVersionSkillEditTests
    {
        private string _root, _source, _project, _ticket;
        private const string ID = "ember-operation-fixture", COMMIT = "0123456789012345678901234567890123456789";
        private static void Put(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text); }
        private static Type Resolve(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t != null);
        [SetUp] public void SetUp()
        {
            _root = Path.GetFullPath(Path.Combine("Library", "ES-" + Guid.NewGuid().ToString("N").Substring(0, 12)));
            _source = Path.Combine(_root, "s"); _project = Path.Combine(_root, "p"); Directory.CreateDirectory(_project);
            Put(Path.Combine(_source, ID, "SKILL.md"), "---\nname: " + ID + "\ndescription: isolated operation fixture\n---\nv1\n");
            Put(Path.Combine(_source, "catalog.json"), JsonUtility.ToJson(new EmberAISkillInstaller.Catalog
                { skills = new[] { new EmberAISkillInstaller.Definition { id = ID } } }));
            EmberAISkillOperationService.TestRoot = _project;
            _ticket = EmberAISkillOperationService.RegisterFixture(_source, COMMIT);
        }
        [TearDown] public void TearDown()
        {
            EmberAISkillOperationService.ReleaseCheck(_ticket); EmberAISkillOperationService.TestRoot = null;
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            { TestContext.Out.WriteLine("Retained skill fixture: " + _root); return; }
            Assert.IsTrue(_root.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar)); Directory.Delete(_root, true);
        }
        private string Preview() => EmberAISkillOperationService.PreviewInstall(_ticket, ID, "0.28.1");
        private string Install(string preview, bool backup = false) => EmberAISkillOperationService.Install(_ticket, ID, preview, "0.28.1", backup);
        private string Target => Path.Combine(_project, ".agents/skills", ID, "SKILL.md");

        [Test] public void TemplateMaintenanceCapability_RequiresActualProtocolAndCore()
        {
            CollectionAssert.IsEmpty(EmberAISkillCapabilities.Check("template-maintenance-v1"));
            foreach (string missing in new[] { "Ember.Core.Editor.EmberProjectOperationService", "Ember.Core.Editor.EmberProjectSetup" })
                Assert.IsNotEmpty(EmberAISkillCapabilities.Check("template-maintenance-v1", n => n == missing ? null : Resolve(n)));
        }
        [TestCase("0.28.0", true, false)][TestCase("0.28.1", false, false)][TestCase("0.28.1", true, true)]
        public void TemplateMaintenanceMinimumAndApi_BothRequired(string version, bool api, bool supported)
        {
            var definition = new EmberAISkillInstaller.Definition { minimumFrameworkVersion = "0.28.1", requiredCapability = "template-maintenance-v1" };
            Assert.AreEqual(supported, EmberAISkillInstaller.Incompatibility(definition, version, _ => api) == null);
        }
        [Test] public void PublicCatalog_SourceInstallsInIsolatedProjectAndIsDiscoverable()
        {
            var package = EmberAISkillInstaller.ReadCatalog(Path.GetFullPath(".agents/skills")).Single(p => p.Definition.id == "ember-template-version");
            Assert.IsNull(EmberAISkillInstaller.Incompatibility(package.Definition, "0.28.1", true));
            Assert.IsNotNull(EmberAISkillInstaller.Incompatibility(package.Definition, "0.28.0", true));
            EmberAISkillInstaller.Install(_project, EmberAISkillInstaller.Inspect(_project, package), "fixture://source", "test-only", COMMIT, false);
            Assert.IsTrue(File.Exists(Path.Combine(_project, ".agents/skills/ember-template-version/SKILL.md")));
            Assert.AreEqual(EmberAISkillInstaller.Status.Current, EmberAISkillInstaller.Inspect(_project, package).Status);
        }
        [Test] public void GeneralFacade_FixedCommitInstallsAndPreservesBusiness()
        {
            Put(Path.Combine(_project, "Assets/Game/keep.txt"), "business");
            string preview = Preview(); StringAssert.Contains(COMMIT, preview); Install(preview);
            Assert.AreEqual("business", File.ReadAllText(Path.Combine(_project, "Assets/Game/keep.txt")));
            StringAssert.Contains(COMMIT, File.ReadAllText(Path.Combine(_project, ".agents/ember-ai-skills.json")));
        }
        [Test] public void GeneralFacade_OwnedLocalChangeRequiresNamedBackup()
        {
            Install(Preview()); File.AppendAllText(Target, "local\n");
            Put(Path.Combine(_source, ID, "SKILL.md"), File.ReadAllText(Path.Combine(_source, ID, "SKILL.md")) + "v2\n");
            Assert.IsTrue(EmberAISkillOperationService.NeedsBackup(_ticket, ID, "0.28.1"));
            string preview = Preview(); Assert.Throws<InvalidOperationException>(() => Install(preview));
            Install(preview, true);
            Assert.IsFalse(File.ReadAllText(Target).Contains("local"));
            Assert.IsTrue(Directory.GetFiles(Path.Combine(_project, ".utmp/ember-ai-skills"), "SKILL.md", SearchOption.AllDirectories).Any(p => File.ReadAllText(p).Contains("local")));
        }
        [TestCase("unmanaged")][TestCase("maintenance")][TestCase("foreign")][TestCase("schema")]
        public void GeneralFacade_ProtectedOwnershipRejected(string kind)
        {
            if (kind == "unmanaged") Put(Target, "manual");
            if (kind == "maintenance") { Put(Path.Combine(_project, "Packages/com.ember/package.json"), "{}"); Put(Path.Combine(_project, ".agents/skills/catalog.json"), "{}"); }
            if (kind == "schema") Put(Path.Combine(_project, ".agents/ember-ai-skills.json"), "{\"schemaVersion\":99,\"skills\":[]}");
            if (kind == "foreign")
            {
                Install(Preview()); string state = Path.Combine(_project, ".agents/ember-ai-skills.json");
                // 写完整正式schema，owner由原安装器统一拒绝。
                var value = JsonUtility.FromJson<EmberAISkillInstaller.State>(File.ReadAllText(state));
                value.schemaVersion = 4; value.skills[0].ownerKind = "template";
                value.skills[0].templateId = "foreign"; value.skills[0].templateVersion = "1.0.0";
                value.skills[0].templateContentHash = new string('f', 32); value.skills[0].templateMode = "deployed";
                File.WriteAllText(state, JsonUtility.ToJson(value));
            }
            bool rejected = false;
            try { string preview = Preview(); rejected = EmberAISkillOperationService.GetInstallBlockReason(_ticket, ID, "0.28.1") != null;
                if (!rejected) Assert.Throws<InvalidOperationException>(() => Install(preview, true)); }
            catch (InvalidDataException) { rejected = true; }
            Assert.IsTrue(rejected);
        }
        [Test] public void GeneralFacade_CacheChangedAfterPreviewRejectsWithoutTargetWrite()
        {
            string preview = Preview(); File.AppendAllText(Path.Combine(_source, ID, "SKILL.md"), "changed");
            Assert.Throws<IOException>(() => Install(preview)); Assert.IsFalse(File.Exists(Target));
        }
        [Test] public void GeneralBatch_SecondFailureDoesNotUndoFirstSingleSkillTransaction()
        {
            Install(Preview()); string first = File.ReadAllText(Target);
            Assert.Throws<InvalidOperationException>(() => EmberAISkillOperationService.PreviewInstall(Guid.NewGuid().ToString("N"), ID, "0.28.1"));
            Assert.AreEqual(first, File.ReadAllText(Target));
        }
        [Test] public void GeneralFacade_LongProjectPathUsesProductionInstallOnce()
        {
            _project = Path.Combine(_root, "project-01234567890123456789012345678901");
            Directory.CreateDirectory(_project); EmberAISkillOperationService.TestRoot = _project;
            string preview = Preview(); Install(preview);
            Assert.IsTrue(File.Exists(Target));
            StringAssert.Contains(COMMIT, File.ReadAllText(Path.Combine(_project, ".agents/ember-ai-skills.json")));
            TestContext.Out.WriteLine("Production Install succeeded once at project length " + _project.Length);
        }
        [Test] public void GeneralFacade_IncomingDeleteShareRefusalPreservesStateAndStage()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows delete-sharing contract");
            string preview = Preview(), owner = Guid.NewGuid().ToString("N"), staged = null;
            FileStream held = null; EmberProjectOperationGate.Reserve(owner); EmberProjectOperationGate.Enter(owner);
            try
            {
                EmberProjectOperationGate.ConfigureWriteGuard(() =>
                {
                    staged = Directory.GetFiles(Path.Combine(_project, ".utmp/ember-ai-skills"), "SKILL.md", SearchOption.AllDirectories).Single();
                    held = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.Read);
                });
                Assert.Throws<IOException>(() => Install(preview));
                Assert.IsFalse(File.Exists(Target));
                Assert.IsFalse(File.Exists(Path.Combine(_project, ".agents/ember-ai-skills.json")));
                Assert.IsTrue(File.Exists(staged));
                Assert.AreEqual(File.ReadAllText(Path.Combine(_source, ID, "SKILL.md")), File.ReadAllText(staged));
            }
            finally { held?.Dispose(); EmberProjectOperationGate.Exit(); EmberProjectOperationGate.Release(owner); }
        }
    }
}
