using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Gate = Ember.UPMManager.Editor.EmberProjectOperationGate;
using Project = Ember.Core.Editor.EmberExtensionProject;
using Review = Ember.Core.Editor.ModuleAssemblyReview;
using Reader = Ember.Core.Editor.ModuleDeclarationReader;

namespace Ember.UI.Tests
{
    internal sealed class EmberImpactFixtureWindow : EditorWindow
    {
        private readonly string[] _roots = { Project.LevelTrial, Project.RoomGraph };
        private readonly ExtensionAssemblyGraph _graph = new(Project.All, Array.Empty<string>());
        private Vector2 _scroll;

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            GUILayout.Label("05/R2    ·    只读隔离夹具     /     目标与 P 不授予当前权限", EditorStyles.boldLabel);
            var live = EmberExtensionCatalog.Resolve(Project.All, Array.Empty<string>());
            var draft = EmberExtensionCatalog.Resolve(Project.All, _roots);
            GUILayout.Label("目标   " + EmberAssemblyRevisionTests.Source(Project.FsmBlueprint), EditorStyles.wordWrappedLabel);
            GUILayout.Label("P   " + EmberAssemblyRevisionTests.Source(Project.LevelTrial), EditorStyles.wordWrappedLabel);
            GUILayout.Label("当前项目   other@1.0.0     ·     草稿   关卡试玩、房间地图     ·     实际   ember.core");
            _graph.Draw(draft, live, _roots);
            GUILayout.Label(ExtensionImpactReview.Describe(live.Enabled, draft.Enabled, _ => null, false), EditorStyles.wordWrappedLabel);
            GUILayout.Label("模块、适配器和 Skill 须在部署重载后核验。", EditorStyles.miniLabel);
            EditorGUILayout.EndScrollView();
        }
    }

    public sealed class EmberAssemblyRevisionTests
    {
        [Test]
        public void AuthorDefaults_OnlySelectedToolsRenewAndDriftBlocksSeal()
        {
            var source = new Project.Configuration { ownerTemplateId = "fixture", ownerTemplateVersion = "1.0.0" };
            Assert.IsNull(Project.ReviewDefaults(source, "fixture", "1.0.1", false));
            source.enabled = new[] { Project.LevelTrial, Project.FsmBlueprint, Project.LevelAuthoring };
            var next = Project.ReviewDefaults(source, "fixture", "1.0.1", false);
            Assert.AreEqual("1.0.0", source.ownerTemplateVersion);
            CollectionAssert.AreEquivalent(source.enabled, next.enabled);
            Assert.IsFalse(Project.ResolveConfiguration(next, "fixture", "1.0.0").IsEnabled(Project.LevelTrial));
            var signed = Project.ReviewDefaults(next, "fixture", "1.0.1", true);
            Assert.IsTrue(Project.ResolveConfiguration(signed, "fixture", "1.0.1").IsEnabled(Project.LevelTrial));
            signed.bindings.Single(x => x.id == Project.LevelRuntime).contentHash = "drift";
            Assert.Throws<InvalidDataException>(() => Project.ReviewDefaults(signed, "fixture", "1.0.1", true));
            Assert.Throws<InvalidDataException>(() => Project.ReviewDefaults(source, "other", "1.0.1", false));
            source.enabled = new[] { Project.LevelTrial, Project.LevelTrial };
            Assert.Throws<InvalidDataException>(() => Project.ReviewDefaults(source, "fixture", "1.0.1", false));
            source.enabled = new[] { Project.LevelTrial, "fixture.missing" };
            Assert.Throws<InvalidOperationException>(() => Project.ReviewDefaults(source, "fixture", "1.0.1", false));
        }

        private const string M = "Game/M.cs";
        private const string Meta = "guid: 0123456789abcdef0123456789abcdef";
        private const string Code = "using Ember.Core; [EmberModule(1, Enabled = true)] public partial class M : EmberSingleton<M>, IEmberModule {}";
        private string _root;
        private string _key;
        private string Assets => _root + "/Assets";
        private string PathOf(string path) => Assets + "/" + path;

        [SetUp]
        public void Setup()
        {
            _key = "Ember.Isolated." + Guid.NewGuid().ToString("N");
            _root = Path.GetFullPath("Library/" + _key);
            Directory.CreateDirectory(PathOf("Game"));
            File.WriteAllText(PathOf(M), Code);
            File.WriteAllText(PathOf(M + ".meta"), Meta);
        }

        private Reader Scan() => Reader.Disk(Assets, null);
        private ModuleTicketStore Store(string domain) => new(_root + "/Journal/", Assets, _key, domain);

        private Review.Ticket Input(Reader source)
        {
            var patch = source.Patch(source.Rows.Keys.ToDictionary(x => x, x => false));
            return new Review.Ticket
            {
                id = Guid.NewGuid().ToString("N"), project = Assets, state = "本地待核", domain = "A",
                input = source.Digest, outside = source.OutsideDigest, output = source.Fingerprint(patch),
                edits = source.Rows.Values.Select(r => new Review.Edit { key = r.Key, path = r.Path,
                    phase = r.Phase, guid = r.Guid, before = r.Raw, after = Reader.Hash(patch[r.Path]),
                    enabled = false, backup = Convert.ToBase64String(File.ReadAllBytes(PathOf(r.Path))) }).ToArray()
            };
        }

        [TestCase("root")]
        [TestCase("asmref")]
        [TestCase("partial")]
        [TestCase("meta")]
        [TestCase("readonly")]
        public void LastGuard(string kind)
        {
            File.WriteAllText(PathOf("Game/B.cs"), Code.Replace(" M ", " B ").Replace("<M>", "<B>"));
            File.WriteAllText(PathOf("Game/B.cs.meta"), Meta.Replace('0', '1'));
            if (kind == "asmref")
            {
                Directory.CreateDirectory(PathOf("Elsewhere"));
                File.WriteAllText(PathOf("Game/X.asmref"), "{\"reference\":\"GUID:" + new string('b', 32) + "\"}");
                File.WriteAllText(PathOf("Elsewhere/X.asmdef"), "{\"name\":\"X\"}");
                File.WriteAllText(PathOf("Elsewhere/X.asmdef.meta"), "guid: " + new string('b', 32));
            }
            var initial = Scan();
            var ticket = Input(initial);
            var files = Directory.GetFiles(PathOf("Game")).ToDictionary(x => x, File.ReadAllBytes);
            bool denied = false;
            void Editable(Review.Edit e, Reader.Declaration row)
            {
                if (e.path == M && denied) throw new IOException("只读 " + M);
            }
            Review.VerifyInputs(ticket, initial, null, Editable);
            Assert.IsEmpty(Gate.Owner);
            Gate.Reserve(_key);
            try
            {
                Gate.Enter(_key);
                try
                {
                    int guards = 0;
                    Gate.ConfigureWriteGuard(() => { guards++; Review.VerifyInputs(ticket, Scan(), initial, Editable); });
                    Gate.ValidateWriteInputs();
                    if (kind == "root") File.WriteAllText(PathOf("Root.asmdef"), "{\"name\":\"Outside\"}");
                    if (kind == "partial") File.WriteAllText(PathOf("Sibling.cs"), "public partial class M {}");
                    if (kind == "meta") File.WriteAllText(PathOf("Elsewhere.cs.meta"), Meta);
                    if (kind == "readonly") denied = true;
                    if (kind == "asmref")
                    {
                        string def = PathOf("Elsewhere/X.asmdef");
                        var stamp = File.GetLastWriteTimeUtc(def);
                        File.WriteAllText(def, "{\"name\":\"Y\"}");
                        File.SetLastWriteTimeUtc(def, stamp);
                    }
                    var fresh = Scan();
                    Assert.AreEqual(initial.Digest, fresh.Digest);
                    if (!denied) Assert.AreNotEqual(initial.OutsideDigest, fresh.OutsideDigest);
                    var patch = initial.Patch(initial.Rows.Keys.ToDictionary(x => x, _ => false));
                    var error = Assert.Throws<IOException>(() => Review.Commit(Assets, patch,
                        ticket.edits.ToDictionary(x => x.path, x => x.before)));
                    Assert.AreEqual(2, guards);
                    foreach (var pair in files) CollectionAssert.AreEqual(pair.Value, File.ReadAllBytes(pair.Key));
                    TestContext.Out.WriteLine($"{kind} {string.Join(",", initial.Rows.Keys)} → {string.Join(",", fresh.Rows.Keys)}\n" +
                        $"P inputs {initial.Digest}\nouter {initial.OutsideDigest} → {fresh.OutsideDigest}\n" +
                        $"guards={guards} unchanged={files.Count} {error.Message}");
                }
                finally { Gate.Exit(); }
            }
            finally { Gate.Release(_key); }
        }

        [TestCase("rollback")]
        [TestCase("interrupted")]
        [TestCase("compile-error")]
        [TestCase("drift")]
        public void Journal(string kind)
        {
            var input = Scan();
            var ticket = Input(input);
            var store = Store("A");
            int writes = 0;
            string Raw() => Reader.Hash(File.ReadAllBytes(PathOf(M)));
            void Trace()
            {
                var t = store.Load();
                TestContext.Out.WriteLine($"{t.state} {store.Pending} compile={store.Status} calls={writes} sha={Raw()} block={store.Block}");
            }
            try
            {
                store.Begin(ticket);
                Trace();
                store.Started(); store.Finished();
                store = Store("B");
                var original = store.Load();
                var next = store.Load();
                next.state = "已写待核";
                var edit = original.edits.Single();
                void Commit()
                {
                    writes++;
                    Assert.True(File.Exists(_root + "/Journal/" + original.id + "-已写待核.json"));
                    Assert.AreEqual(original.state, store.Load().state);
                    Review.VerifyInputs(original, Scan(), input, (_, _) => { });
                    if (kind == "rollback")
                    {
                        var ex = new IOException("模拟事务已回滚");
                        ex.Data["EmberRollbackCompleted"] = true;
                        throw ex;
                    }
                    File.WriteAllBytes(PathOf(M), input.Patch(new() { [edit.key] = false })[M]);
                }
                if (kind == "rollback" || kind == "interrupted")
                {
                    string old = store.Pending;
                    Assert.Throws<IOException>(() => store.Transition(original, next, Commit, () => throw new IOException("指针切换前中断")));
                    store = Store("C");
                    Trace();
                    Assert.AreEqual(old, store.Pending);
                    Assert.AreEqual(kind == "rollback" ? edit.before : edit.after, Raw());
                    if (kind == "rollback")
                    {
                        Assert.IsEmpty(store.Block);
                        store.Forget();
                        var replacement = Input(Scan());
                        store.Begin(replacement);
                        Assert.AreEqual(replacement.id, store.Load().id);
                    }
                    else
                    {
                        StringAssert.Contains(old, store.Block);
                        StringAssert.Contains("人工", store.Block);
                        Assert.Throws<IOException>(() => store.Transition(original, next, Commit));
                    }
                    Assert.AreEqual(1, writes);
                    return;
                }
                store.Transition(original, next, Commit);
                Trace();
                Assert.AreEqual(edit.after, Raw());
                store.Started(); store.Failed("fixture.cs CS0000"); store.Finished();
                store = Store("C");
                var written = store.Load();
                Trace();
                Assert.AreEqual("已写待核", written.state);
                Assert.Throws<IOException>(() => store.Require(written, false, false));
                Assert.Throws<IOException>(() => store.Transition(original, next, Commit));
                var reverse = store.Load();
                reverse.state = "还原待核";
                void Restore()
                {
                    store.Require(written, true, true);
                    Review.VerifyInputs(written, Scan(), null, (_, _) => { });
                    store.Transition(written, reverse, () =>
                    {
                        writes++;
                        File.WriteAllBytes(PathOf(M), Convert.FromBase64String(written.edits.Single().backup));
                    });
                }
                if (kind == "drift")
                {
                    File.AppendAllText(PathOf(M), "// external");
                    string drift = Raw();
                    Assert.Throws<IOException>(Restore);
                    Assert.AreEqual(1, writes);
                    Assert.AreEqual(drift, Raw());
                    Trace();
                    return;
                }
                Restore();
                store.Started(); store.Finished();
                store = Store("D");
                Trace();
                store.Require(store.Load(), false, false);
                Assert.AreEqual(edit.before, Raw());
                Assert.Throws<IOException>(Restore);
                Assert.AreEqual(2, writes);
            }
            finally { store.Forget(); }
        }

        [Test]
        public void MatchingOwnerAndUnknownCompatibility()
        {
            int calls = 0;
            var external = new EmberExtensionDefinition("fixture.provider", "Adapter", EmberExtensionKind.EditorExtension,
                new[] { Project.Core }, checkCompatibility: () => { calls++; return null; });
            Project.Register(external);
            try
            {
                var structural = new EmberExtensionDefinition(external.Id, external.DisplayName, external.Kind, external.Dependencies);
                var bindings = Project.Identities(EmberExtensionCatalog.Resolve(new[] { structural, Project.All.Single(x => x.Id == Project.Core) },
                    new[] { external.Id }));
                var config = new Project.Configuration { ownerTemplateId = "fixture", ownerTemplateVersion = "1.0.0",
                    enabled = new[] { external.Id }, bindings = bindings };
                var defaults = new Project.Configuration { ownerTemplateId = "fixture", ownerTemplateVersion = "1.0.0",
                    enabled = new[] { Project.RoomGraph } };
                string report = ExtensionImpactReview.Source(new TemplateInfo { id = "fixture", version = "1.0.0" },
                    file => file == ExtensionImpactReview.Defaults ? Encoding.UTF8.GetBytes(JsonUtility.ToJson(defaults)) : null,
                    Encoding.UTF8.GetBytes(JsonUtility.ToJson(config)), new[] { Project.Core });
                StringAssert.Contains("采用同 owner", report);
                StringAssert.Contains("默认闭包", report);
                StringAssert.Contains(Project.LevelAuthoring, report);
                StringAssert.Contains("自定义兼容条件待目标重载复核", report);
                Assert.Zero(calls);
                TestContext.Out.WriteLine(report + " callback count=" + calls);
            }
            finally { Project.Unregister(external); }
        }

        [Test]
        public void AlteredTicketCannotWrite()
        {
            var store = Store("A");
            try
            {
                store.Begin(Input(Scan()));
                store.Started();
                store.Finished();
                store = Store("B");
                var t = store.Load();
                var next = store.Load();
                next.state = "已写待核";
                int calls = 0;
                File.AppendAllText(store.Pending, " ");
                Assert.Throws<IOException>(() => store.Transition(t, next, () => calls++));
                Assert.Zero(calls);
                Assert.AreEqual(Code, File.ReadAllText(PathOf(M)));
            }
            finally { store.Forget(); }
        }

        [Test]
        public void DynamicPanel()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var panel = new EmberExtensionPanel();
            var type = panel.GetType();
            type.GetField("_draft", flags).SetValue(panel, new Project.Configuration());
            var previous = panel.SyncCatalog();
            var a = new EmberExtensionDefinition("fixture.dynamic", "A", EmberExtensionKind.EditorExtension, new[] { Project.Core });
            var b = new EmberExtensionDefinition(a.Id, "B", a.Kind, new[] { Project.FsmRuntime });
            try
            {
                Assert.False(previous.Nodes.ContainsKey(a.Id));
                Project.Register(a);
                var graph = panel.SyncCatalog();
                Assert.AreEqual(a, graph.Nodes[a.Id]);
                graph.Selected = a.Id;
                type.GetField("_stamp", flags).SetValue(panel, "expired");
                type.GetField("_preview", flags).SetValue(panel, "old preview");
                Project.Unregister(a);
                Project.Register(b);
                graph = panel.SyncCatalog();
                Assert.IsNull(type.GetField("_stamp", flags).GetValue(panel));
                Assert.IsNull(type.GetField("_preview", flags).GetValue(panel));
                Assert.AreEqual(b.Id, graph.Selected);
                Assert.AreEqual(Project.FsmRuntime, graph.Dependencies(b.Id).Single());
                Assert.True(EmberExtensionCatalog.Resolve(Project.All, new[] { b.Id }).IsEnabled(Project.FsmRuntime));
                Project.Unregister(b);
                graph = panel.SyncCatalog();
                Assert.AreEqual(Project.Core, graph.Selected);
                Assert.False(graph.Ids.Contains(b.Id));
                Assert.False(EmberExtensionCatalog.Resolve(Project.All, new[] { b.Id }).IsEnabled(b.Id));
                TestContext.Out.WriteLine("same panel: missing → A/core → B/fsm.runtime → removed, selected=core, preview=null");
            }
            finally { Project.Unregister(a); Project.Unregister(b); }
        }

        internal static string Source(string id)
        {
            byte[] Config(string root, string owner) => Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Project.Configuration
                { ownerTemplateId = owner, ownerTemplateVersion = "1.0.0", enabled = new[] { root } }));
            return ExtensionImpactReview.Source(new TemplateInfo { id = "fixture", version = "1.0.0" },
                p => p == ExtensionImpactReview.Defaults ? Config(id, "fixture") : null,
                Config(Project.RoomGraph, "other"), new[] { Project.Core });
        }

        [Test]
        public void TargetAndCandidate()
        {
            string target = Source(Project.FsmBlueprint), p = Source(Project.LevelTrial);
            StringAssert.Contains("FSM 蓝图操作与接线", target);
            StringAssert.Contains("忽略异主", target);
            StringAssert.Contains(Project.FsmRuntime, target);
            StringAssert.Contains(Project.LevelAuthoring, p);
            StringAssert.Contains("未签收", p);
            StringAssert.DoesNotContain(Project.RoomGraph, p);
            string skill = ExtensionImpactReview.Describe(new[] { Project.LevelTrial }, Array.Empty<string>(),
                file => file.EndsWith("catalog.json") ? Encoding.UTF8.GetBytes("{\"skills\":[{\"id\":\"fixture\",\"requiredExtensions\":[\"ember.level.trial\"],\"requiredModuleScope\":\"scope.fixture\"}]}") : null, false);
            StringAssert.Contains("－ Skill fixture", skill);
            StringAssert.Contains("scope.fixture", skill);
            TestContext.Out.WriteLine(target + "\n" + p + "\n" + skill);
        }
    }
}
