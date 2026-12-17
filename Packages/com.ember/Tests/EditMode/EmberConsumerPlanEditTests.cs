// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using NUnit.Framework;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;

namespace Ember.UI.Tests
{
    public sealed partial class EmberTemplatePatchEditTests
    {
        internal Plans.Plan ReviewFixture()
        {
            Asset(_project, "Assets/Game/Shared.txt", "local");
            Asset(_source, "Game/Shared.txt", "incoming");
            Asset(_source, "Game/Added.txt", "new");
            return Plans.Fixture(_project, _source, Info("1.2.1"));
        }

        [Test]
        public void ConsumerConflictProjection()
        {
            var plan = ReviewFixture();
            string before = Fingerprint();
            Assert.Throws<InvalidOperationException>(() => Plans.Apply(plan));
            Assert.AreEqual(before, Fingerprint());
            var choices = plan.Patch.Changes.Where(c => c.IsConflict)
                .ToDictionary(c => c.UnitPath, c => TemplateConflictChoice.KeepChild);
            Plans.Resolve(plan, choices);
            var original = plan.Final();
            foreach (string key in choices.Keys.ToArray()) choices[key] = TemplateConflictChoice.AcceptParent;
            Plans.Resolve(plan, choices);
            var final = plan.Final();
            Assert.AreNotEqual(original.Digest, final.Digest);
            Assert.AreEqual(before, Fingerprint());
            var result = Plans.Apply(plan);
            Assert.AreEqual("同步步骤完成", result.state, result.error);
            foreach (string path in final.Paths)
                CollectionAssert.AreEqual(final.Read(path), File.ReadAllBytes(Path.Combine(_project, "Assets", path)));
            Assert.AreEqual("1.2.1", Record().version);
            Assert.AreEqual(Record().contentHash, EmberProjectSetup.ComputeTemplateContentHash(
                Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath, "Assets")));
            Assert.AreEqual(final.Digest, Plans.Latest(_project).expected);
            TestContext.Out.WriteLine(result.Summary + final.Digest);
        }

        [TestCase("cancel")]
        [TestCase("same-stat")]
        [TestCase("record")]
        [TestCase("owner")]
        [TestCase("baseline")]
        public void ConsumerReject(string kind)
        {
            var plan = Plans.Fixture(_project, _source, Info("1.2.1"));
            if (kind == "cancel") plan.Cancel();
            if (kind == "same-stat")
            {
                string path = Path.Combine(_project, "Assets/Game/Shared.txt");
                var stamp = File.GetLastWriteTimeUtc(path);
                var bytes = File.ReadAllBytes(path);
                bytes[0] ^= 1;
                File.WriteAllBytes(path, bytes);
                File.SetLastWriteTimeUtc(path, stamp);
            }
            if (kind == "record") File.AppendAllText(Path.Combine(_project, RecordPath), " ");
            if (kind == "owner") Directory.CreateDirectory(Path.Combine(_project, ".agents"));
            if (kind == "owner") File.AppendAllText(Path.Combine(_project, ".agents/ember-ai-skills.json"), " ");
            if (kind == "baseline") File.AppendAllText(Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath, "template.json"), " ");
            var before = EmberTemplateRawTree.Capture(_project);
            Assert.Catch(() => Plans.Apply(plan));
            before.Verify(_project);
            Assert.IsNull(Plans.Latest(_project));
        }

        [Test]
        public void ConsumerDeployModes()
        {
            string root = Path.Combine(_root, "Empty");
            Directory.CreateDirectory(root);
            var target = Info("1.2.0");
            var first = Plans.Fixture(root, _source, target);
            Assert.AreEqual(Plans.Mode.First, first.Action);
            VerifyDeployment(first);
            string path = Path.Combine(root, "Assets/Game/Shared.txt");
            File.Delete(path);
            var repair = Plans.Fixture(root, _source, target);
            Assert.AreEqual(Plans.Mode.Repair, repair.Action);
            VerifyDeployment(repair);
            Assert.IsTrue(File.Exists(path));
            foreach (var mode in new[] { Plans.Mode.Reinstall, Plans.Mode.Replace, Plans.Mode.Switch })
            {
                if (mode == Plans.Mode.Replace) target.version = "2.0.0";
                if (mode == Plans.Mode.Switch) target.id = "other";
                var plan = Plans.Fixture(root, _source, target, true);
                Assert.AreEqual(mode, plan.Action);
                VerifyDeployment(plan);
            }
        }

        private static void VerifyDeployment(Plans.Plan plan)
        {
            var expected = plan.Final();
            var result = Plans.Apply(plan);
            Assert.AreEqual("同步步骤完成", result.state, result.error);
            Assert.IsTrue(result.committed);
            Assert.AreEqual(result.steps.Length, result.step);
            var saved = Plans.Latest(plan.Root);
            Assert.AreEqual(plan.Id, saved.id);
            Assert.AreEqual(expected.Digest, saved.expected);
            foreach (string path in expected.Paths)
                CollectionAssert.AreEqual(expected.Read(path), File.ReadAllBytes(Path.Combine(plan.Root, "Assets", path)));
            var record = EmberProjectSetup.ResolveActiveDeployment(UnityEngine.JsonUtility.FromJson<DeployedTemplatesData>(
                File.ReadAllText(Path.Combine(plan.Root, RecordPath))));
            Assert.AreEqual(plan.Target.id, record.templateId);
            Assert.AreEqual(plan.Target.version, record.version);
            Assert.AreEqual(plan.Target.contentHash, record.contentHash);
            Assert.AreEqual(record.contentHash, EmberProjectSetup.ComputeTemplateContentHash(
                Path.Combine(plan.Root, EmberProjectSetup.DeploymentBaselinePath, "Assets")));
            TestContext.Out.WriteLine(UnityEngine.JsonUtility.ToJson(saved));
        }

        [Test]
        public void ConsumerVersionRules()
        {
            var old = Record();
            foreach (string version in new[] { "1.1.9", "2.0.0", "1.2.+1", "1.2" })
                Assert.Catch(() => Plans.Classify(old, Info(version), false));
            var target = Info("1.2.0");
            target.contentHash = "different";
            Assert.Catch(() => Plans.Classify(old, target, false));
            target.version = "1.2.2";
            Assert.Catch(() => Plans.Classify(old, target, false));
            Assert.Catch(() => Plans.Classify(old, target, true));
            old.contentHash = "";
            Assert.Catch(() => Plans.Classify(old, Info("1.2.2"), false));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ConsumerRecovery(bool rollback)
        {
            Asset(_source, "Game/Shared.txt", "new");
            var plan = Plans.Fixture(_project, _source, Info("1.2.1"));
            var raw = EmberTemplateRawTree.Capture(Path.Combine(_project, "Assets"));
            var baseline = EmberTemplateRawTree.Capture(Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath));
            var steps = new List<string>();
            var receipt = Plans.Apply(plan, i => { if (rollback) throw new IOException("fixture rollback"); },
                steps.Add, point =>
                {
                    if (point == "before:Build Settings") throw new IOException("fixture before step");
                });
            TestContext.Out.WriteLine(receipt.Summary);
            Assert.AreEqual(rollback ? "已回滚" : "文件已提交，后处理待办", receipt.state, receipt.error);
            Assert.AreEqual(rollback ? 0 : 1, steps.Count);
            Assert.AreEqual(!rollback, receipt.committed);
            if (rollback)
            {
                raw.Verify(Path.Combine(_project, "Assets"));
                baseline.Verify(Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath));
            }
            else
            {
                Assert.AreEqual("1.2.1", Record().version);
                var retry = Plans.Fixture(_project, _source, Info("1.2.1"));
                var pending = EmberTemplateRawTree.Capture(_project);
                Assert.Catch(() => Plans.Apply(retry));
                pending.Verify(_project);
                Assert.AreEqual(1, Plans.Latest(_project).step);
                Assert.AreEqual("同步步骤完成", Plans.ResumeFixture(plan, steps.Add).state);
                TestContext.Out.WriteLine("原 ID 续办：" + string.Join(", ", steps));
                CollectionAssert.AreEqual(receipt.steps, steps);
                var resumed = Plans.Latest(_project);
                Assert.AreEqual(receipt.id, resumed.id);
                Assert.AreEqual(receipt.identity, resumed.identity);
                Assert.AreEqual(receipt.baseline, resumed.baseline);
                Assert.AreEqual(receipt.expected, resumed.expected);
                TestContext.Out.WriteLine(UnityEngine.JsonUtility.ToJson(resumed));
                Assert.Catch(() => Plans.ResumeFixture(plan, steps.Add));
            }
            var after = EmberTemplateRawTree.Capture(_project);
            Assert.Catch(() => Plans.Apply(plan));
            after.Verify(_project);
            Assert.AreEqual(receipt.id, Plans.Latest(_project).id);
        }
    }
}
