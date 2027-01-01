// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;

namespace Ember.UI.Tests
{
    public sealed class EmberConsumerDeploymentPanelTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ReadOnlyImportKeepsDirtyButProtectsAuthorAndImporter(bool managed)
        {
            string parent = managed ? "Assets/Settings" : "Assets";
            string root = parent + "/ConsumerDirty" + Guid.NewGuid().ToString("N");
            Assert.IsNotEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(root)));
            try
            {
                string path = root + "/Example.shader";
                File.WriteAllText(path, "Shader \"Hidden/" + root + "\" { SubShader { Pass {} } }");
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                Assert.IsNotNull(shader);
                var importer = (ShaderImporter)AssetImporter.GetAtPath(path);
                byte[] source = File.ReadAllBytes(path), meta = File.ReadAllBytes(path + ".meta");
                EditorUtility.SetDirty(shader);
                int count = EditorUtility.GetDirtyCount(shader);
                Plans.CheckAssetChange(shader, Plans.AssetPhase.Preview);
                Plans.CheckAssetChange(shader, Plans.AssetPhase.Preview);
                Plans.CheckAssetChange(shader, Plans.AssetPhase.Resume);
                Plans.CheckAssetChange(shader, Plans.AssetPhase.AfterRefresh);
                if (managed)
                {
                    var relative = path.Substring("Assets/".Length);
                    var nodes = new SortedDictionary<string, string>(StringComparer.Ordinal)
                        { [relative] = "F:source", [relative + ".meta"] = "F:meta" };
                    var same = new Plans.Projection(Application.dataPath, nodes);
                    Plans.CheckAssetChange(shader, Plans.AssetPhase.Write, same);
                    Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(shader, Plans.AssetPhase.Write));
                    foreach (string key in nodes.Keys.ToArray())
                    {
                        var missing = new SortedDictionary<string, string>(nodes, StringComparer.Ordinal);
                        missing.Remove(key);
                        var deleted = new Plans.Projection(Application.dataPath, missing);
                        Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(shader, Plans.AssetPhase.Write, deleted));
                        var changed = EmberTemplateTemporaryDirectory.Run(Directory.GetParent(Application.dataPath).FullName,
                            "EmberPatchPreview", stage =>
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(stage, relative)));
                                File.WriteAllBytes(Path.Combine(stage, relative), source);
                                File.WriteAllBytes(Path.Combine(stage, relative + ".meta"), meta);
                                File.AppendAllText(Path.Combine(stage, key), "\n");
                                return new Plans.Projection(stage, nodes);
                            });
                        Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(shader, Plans.AssetPhase.Write, changed));
                    }
                }
                else Plans.CheckAssetChange(shader, Plans.AssetPhase.Write);
                Assert.IsTrue(EditorUtility.IsDirty(shader));
                Assert.AreEqual(count, EditorUtility.GetDirtyCount(shader));

                var material = new Material(shader);
                AssetDatabase.CreateAsset(material, root + "/Author.mat");
                material.renderQueue = 3012;
                EditorUtility.SetDirty(material);
                var textPath = root + "/Source.txt";
                File.WriteAllText(textPath, "author");
                AssetDatabase.ImportAsset(textPath, ImportAssetOptions.ForceSynchronousImport);
                var text = AssetDatabase.LoadAssetAtPath<TextAsset>(textPath);
                EditorUtility.SetDirty(text);
                foreach (Plans.AssetPhase phase in Enum.GetValues(typeof(Plans.AssetPhase)))
                {
                    Assert.That(Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(material, phase))
                        .Message, Does.Contain("Author.mat"));
                    Assert.That(Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(text, phase))
                        .Message, Does.Contain("Source.txt"));
                }

                importer.userData = "pending";
                EditorUtility.SetDirty(importer);
                foreach (Plans.AssetPhase phase in Enum.GetValues(typeof(Plans.AssetPhase)))
                    foreach (var item in new UnityEngine.Object[] { shader, importer })
                        Assert.That(Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(item, phase))
                            .Message, Does.Contain("ShaderImporter").And.Contain(path));
                Assert.AreEqual("pending", importer.userData);
                CollectionAssert.AreEqual(source, File.ReadAllBytes(path));
                CollectionAssert.AreEqual(meta, File.ReadAllBytes(path + ".meta"));
            }
            finally { AssetDatabase.DeleteAsset(root); }
        }

        [Test]
        public void RetryOnlyForMatchingRolledBackDeployment()
        {
            var receipt = new Plans.Receipt { templateId = "target", state = "已回滚", steps = new[] { "Refresh" } };
            Assert.IsTrue(EmberProjectSetupPanel.CanRetryDeployment(receipt, "target"));
            Assert.IsFalse(EmberProjectSetupPanel.CanRetryDeployment(receipt, "other"));
            receipt.cleanup = "Recovery~";
            Assert.IsFalse(EmberProjectSetupPanel.CanRetryDeployment(receipt, "target"));
            receipt.cleanup = null;
            receipt.committed = true;
            Assert.IsFalse(EmberProjectSetupPanel.CanRetryDeployment(receipt, "target"));
            receipt.committed = false;
            receipt.state = "需要人工恢复";
            Assert.IsFalse(EmberProjectSetupPanel.CanRetryDeployment(receipt, "target"));
        }

        [Test]
        public void SummaryKeepsStackAndPathsInFullReceipt()
        {
            var receipt = new Plans.Receipt { steps = new[] { "Refresh" }, Path = "Library/receipt",
                title = "首次部署\n场景迁移清单\n受影响路径",
                error = "启动场景校验失败\r\n  at Scene.Check()" };
            Assert.AreEqual("启动场景校验失败", EmberProjectSetupPanel.FirstLine(receipt.error));
            string summary = EmberProjectSetupPanel.ReceiptMessage(receipt);
            StringAssert.Contains("首次部署", summary);
            StringAssert.Contains("启动场景校验失败", summary);
            StringAssert.DoesNotContain("场景迁移清单", summary);
            StringAssert.DoesNotContain("Scene.Check()", summary);
            StringAssert.Contains(receipt.title, receipt.Summary);
            StringAssert.Contains(receipt.error, receipt.Summary);
            StringAssert.Contains(receipt.Path, receipt.Summary);
            Assert.AreEqual(180, EmberProjectSetupPanel.FirstLine(new string('x', 500)).Length);
        }

        [Test]
        public void ResumeRequestsOnlyMissingCompilationForMatchingModuleTicket()
        {
            var receipt = new Plans.Receipt { id = "op", expected = "digest", committed = true,
                steps = new[] { "Refresh" }, step = 1 };
            var ticket = new ModuleAssemblyReview.Ticket { id = "op", projection = "digest", state = "部署待核" };
            Assert.IsTrue(EmberProjectSetupPanel.NeedsModuleCompilation(receipt, ticket, "等待编译"));
            Assert.IsFalse(EmberProjectSetupPanel.NeedsModuleCompilation(receipt, ticket, "编译完成"));
            ticket.id = "other";
            Assert.IsFalse(EmberProjectSetupPanel.NeedsModuleCompilation(receipt, ticket, "等待编译"));
            ticket.id = "op";
            receipt.step = 0;
            Assert.IsFalse(EmberProjectSetupPanel.NeedsModuleCompilation(receipt, ticket, "等待编译"));
        }
    }

    public sealed class EmberConsumerReviewTests
    {
        private string _root, _source, _project;
        private const string Empty = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";
        private string Journal => Path.Combine(_project, "Library/EmberConsumerOperation.json");

        [SetUp]
        public void SetUp()
        {
            _root = Path.GetFullPath("Library/EmberPatchTests-" + Guid.NewGuid().ToString("N"));
            _source = Path.Combine(_root, "Source");
            _project = Path.Combine(_root, "Project");
            Directory.CreateDirectory(_project);
        }

        [TearDown]
        public void TearDown()
        {
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Passed)
                Directory.Delete(_root, true);
            else TestContext.Out.WriteLine(_root);
        }

        private Plans.Plan Pending()
        {
            var plan = new Plans.Plan { Root = _project };
            var r = new Plans.Receipt { schema = 2, id = plan.Id, input = Empty, expected = Empty, baseline = Empty,
                identity = Empty, title = "回执隔离夹具", templateId = "fixture", committed = true, simulated = true,
                patch = true, prune = true, steps = new[] { "Refresh", "Build Settings", "场景映射" }, state = "文件已提交，后处理待办" };
            typeof(Plans).GetMethod("Save", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { _project, r, null });
            return plan;
        }

        [TestCase("callback")]
        [TestCase("progress:1")]
        [TestCase("progress:3")]
        public void UnknownStepCannotReplay(string fault)
        {
            var plan = Pending();
            var calls = new List<string>();
            var r = Plans.ResumeFixture(plan, name =>
            {
                calls.Add(name);
                if (fault == "callback") throw new IOException(fault);
            }, point => { if (point == fault) throw new IOException(fault); });
            Assert.IsTrue(r.running);
            Assert.IsFalse(r.CanResume);
            var saved = Plans.Latest(_project);
            StringAssert.Contains(fault, saved.Summary);
            StringAssert.Contains("结果未知", saved.Summary);
            StringAssert.Contains(Journal, saved.Summary);
            Assert.AreEqual(fault == "progress:3" ? 3 : 1, calls.Count);
            Assert.Throws<InvalidOperationException>(() => Plans.ResumeFixture(plan, calls.Add));
            Assert.AreEqual(saved.step + 1, calls.Count);
            TestContext.Out.WriteLine(string.Join(",", calls) + "\n" + saved.Summary);
        }

        [Test]
        public void ReentryAndTerminal()
        {
            var p = Pending();
            var calls = new List<string>();
            var result = Plans.ResumeFixture(p, step =>
            {
                calls.Add(step);
                Assert.Throws<InvalidOperationException>(() => Plans.ResumeFixture(p, calls.Add));
                Assert.Throws<InvalidOperationException>(() => Plans.Apply(p));
            });
            CollectionAssert.AreEqual(result.steps, calls);
            Assert.IsTrue(result.Complete);
            var saved = Plans.Latest(_project);
            Assert.IsFalse(saved.Pending);
            StringAssert.Contains("Skill：待核", saved.Summary);
            StringAssert.Contains("编译：待核", saved.Summary);
            StringAssert.Contains("资源导入：待核", saved.Summary);
            Assert.Throws<InvalidOperationException>(() => Plans.ResumeFixture(p, calls.Add));
            Assert.AreEqual(3, calls.Count);
            TestContext.Out.WriteLine(string.Join(",", calls) + "\n" + saved.Summary);
        }

        [TestCase("old")]
        [TestCase("cleanup")]
        [TestCase("full")]
        [TestCase("bad")]
        [TestCase("drift")]
        [TestCase("id")]
        public void ConservativeRead(string kind)
        {
            var plan = Pending();
            var r = Plans.Latest(_project);
            if (kind == "drift") Write(_project, "Assets/Game/User.txt", "external");
            else if (kind == "id") plan = new Plans.Plan { Root = _project };
            else
            {
                if (kind != "bad") { r.schema = 0; r.seal = ""; }
                if (kind == "full" || kind == "cleanup") r.step = 3;
                if (kind == "cleanup") r.cleanup = "Recovery";
                if (kind == "bad") r.step = 1;
                File.WriteAllText(Journal, JsonUtility.ToJson(r));
            }
            int count = 0;
            var before = EmberTemplateRawTree.Capture(_project);
            var ex = Assert.Catch(() => Plans.ResumeFixture(plan, x => count++));
            Assert.AreEqual(0, count);
            before.Verify(_project);
            if (kind != "bad")
            {
                var saved = Plans.Latest(_project);
                if (kind == "full") Assert.IsFalse(saved.Pending);
                if (kind == "old" || kind == "cleanup") Assert.IsTrue(saved.Pending);
                TestContext.Out.WriteLine(saved.Summary);
            }
            TestContext.Out.WriteLine(kind + " calls=0 " + ex.Message);
        }

        private static void Write(string root, string path, string value)
        {
            string file = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, value);
        }

        private static string Meta(bool folder = false) => "fileFormatVersion: 2\nguid: " +
            Guid.NewGuid().ToString("N") + "\n" + (folder ? "folderAsset: yes\n" : "");

        private TemplateInfo Prepare(string scenario)
        {
            string baseline = Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath);
            var old = new TemplateInfo { id = "fixture", version = "1.2.0", frameworkVersion = "0.14.4", schemaVersion = 2 };
            string meta = Meta();
            foreach (string assets in new[] { _source, Path.Combine(_project, "Assets"), Path.Combine(baseline, "Assets") })
            {
                if (scenario == "missing" && assets.StartsWith(baseline, StringComparison.Ordinal)) continue;
                Write(assets, "Game/File.txt", assets == _source ? "new" : "old");
                Write(assets, "Game/File.txt.meta", meta);
                if (scenario != "type") continue;
                foreach (string name in new[] { "A", "B" })
                {
                    bool folder = (assets == _source) == (name == "A");
                    string unit = "Game/" + name;
                    Write(assets, unit + ".meta", Meta(folder));
                    if (folder)
                    {
                        Write(assets, unit + "/Child.txt", "child");
                        Write(assets, unit + "/Child.txt.meta", Meta());
                    }
                    else Write(assets, unit, "file");
                }
            }
            old.contentHash = old.versionedContentHash = EmberProjectSetup.ComputeTemplateContentHash(
                scenario == "missing" ? Path.Combine(_project, "Assets") : Path.Combine(baseline, "Assets"));
            var record = new DeployedTemplateRecord { templateId = old.id, version = old.version, contentHash = old.contentHash };
            Write(_project, EmberProjectSetup.DeployedRecordsPath, JsonUtility.ToJson(new DeployedTemplatesData
                { activeTemplateId = old.id, records = new List<DeployedTemplateRecord> { record } }));
            if (scenario == "wrong") old.id = "different";
            if (scenario != "missing") Write(baseline, "template.json", JsonUtility.ToJson(old));
            string hash = EmberProjectSetup.ComputeTemplateContentHash(_source);
            return new TemplateInfo { id = "fixture", version = "1.2.1", frameworkVersion = "0.14.4",
                schemaVersion = 2, contentHash = hash, versionedContentHash = hash };
        }

        [TestCase("missing")]
        [TestCase("wrong")]
        public void InvalidOriginal(string scenario)
        {
            var target = Prepare(scenario);
            var before = EmberTemplateRawTree.Capture(_project);
            var ex = Assert.Throws<InvalidDataException>(() => Plans.Fixture(_project, _source, target));
            StringAssert.Contains("身份不匹配", ex.Message);
            before.Verify(_project);
            Assert.IsNull(Plans.Latest(_project));
            TestContext.Out.WriteLine(scenario + " raw unchanged " + ex.Message);
        }

        [Test]
        public void SameStatExpires()
        {
            var plan = Plans.Fixture(_project, _source, Prepare("normal"));
            string path = Path.Combine(_project, "Assets/Game/File.txt");
            var time = File.GetLastWriteTimeUtc(path);
            File.WriteAllText(path, "mod");
            File.SetLastWriteTimeUtc(path, time);
            var before = EmberTemplateRawTree.Capture(_project);
            var ex = Assert.Throws<IOException>(() => Plans.Apply(plan));
            StringAssert.Contains("File.txt", ex.Message);
            Assert.IsTrue(plan.Closed);
            Assert.IsNull(plan.Candidate);
            Assert.IsEmpty(plan.Choices);
            Assert.Catch(() => plan.Final());
            before.Verify(_project);
            Assert.IsNull(Plans.Latest(_project));
            TestContext.Out.WriteLine("raw unchanged " + ex.Message);
        }

        [TestCase("generated")]
        [TestCase("seeded")]
        [TestCase("guid")]
        public void OwnershipAndIdentity(string kind)
        {
            var target = Prepare("normal");
            if (kind == "guid")
            {
                Write(_project, "Assets/Game/File.txt", "new");
                Write(_project, "Assets/Game/File.txt.meta", Meta());
            }
            else if (kind == "generated") target.generatedFiles.Add("Game/File.txt");
            else target.seededFiles.Add("Game/File.txt");
            var plan = Plans.Fixture(_project, _source, target);
            var unit = plan.Patch.Changes.Single(x => x.UnitPath == "Game/File.txt");
            Assert.AreEqual(kind == "guid" ? TemplateChangeKind.IdentityDrift :
                kind == "generated" ? TemplateChangeKind.KeepChildGenerated : TemplateChangeKind.KeepChildSeeded, unit.Kind);
            Assert.AreEqual(TemplateConflictChoice.KeepChild, unit.RecommendedChoice);
            TestContext.Out.WriteLine(unit.UnitPath + " " + unit.Kind + " " + unit.RecommendedChoice);
        }

        [Test]
        public void BothPathTypes()
        {
            var plan = Plans.Fixture(_project, _source, Prepare("type"));
            var conflicts = plan.Patch.Changes.Where(x => x.IsConflict).ToArray();
            Assert.AreEqual(2, conflicts.Length);
            Assert.IsTrue(conflicts.All(c => c.UnitKind == TemplateChangeUnitKind.PathTypeConflict));
            var before = EmberTemplateRawTree.Capture(_project);
            Assert.Throws<InvalidOperationException>(() => Plans.Apply(plan));
            before.Verify(_project);
            var choices = conflicts.ToDictionary(c => c.UnitPath, c => TemplateConflictChoice.KeepChild);
            foreach (var c in conflicts)
            {
                choices[c.UnitPath] = TemplateConflictChoice.AcceptParent;
                var ex = Assert.Throws<InvalidOperationException>(() => Plans.Resolve(plan, choices));
                StringAssert.Contains("补丁不能改变路径类型", ex.Message);
                Assert.IsNull(plan.Candidate);
                before.Verify(_project);
                Assert.IsNull(Plans.Latest(_project));
                TestContext.Out.WriteLine("raw unchanged " + ex.Message);
                choices[c.UnitPath] = TemplateConflictChoice.KeepChild;
            }
            Plans.Resolve(plan, choices);
            var final = plan.Final();
            string assets = Path.Combine(_project, "Assets");
            foreach (var path in new[] { "Game/A", "Game/A.meta", "Game/B.meta", "Game/B/Child.txt", "Game/B/Child.txt.meta" })
                CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(assets, path)), final.Read(path));
            var receipt = Plans.Apply(plan);
            Assert.IsTrue(receipt.Complete, receipt.Summary);
            foreach (var path in final.Paths)
                CollectionAssert.AreEqual(final.Read(path), File.ReadAllBytes(Path.Combine(assets, path)));
            Assert.AreEqual(final.Digest, Plans.Latest(_project).expected);
            Assert.AreEqual(plan.Target.contentHash, EmberProjectSetup.ComputeTemplateContentHash(
                Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath, "Assets")));
            TestContext.Out.WriteLine(string.Join(", ", final.Paths) + "\n" + JsonUtility.ToJson(receipt));
        }
    }
}
