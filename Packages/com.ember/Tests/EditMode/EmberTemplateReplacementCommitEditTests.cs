// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using Microsoft.Win32.SafeHandles;
using NUnit.Framework;
using UnityEngine;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;

namespace Ember.UI.Tests
{
    /// <summary>Production Load caller, including installer preparation, strict restage and caller finally.</summary>
    public sealed class EmberTemplateReplacementCommitEditTests
    {
        #region 内部参数
        private static readonly string[] Roots = { "Game", "Resources", "Ember/Editor", "Settings", "GameResource" };
        private string _root, _project, _source;
        private TemplateInfo _info;
        private EmberAISkillInstaller.TemplatePreview _preview;
        private EmberTemplateCommitOptions _options;
        private EmberTemplateRawTree[] _before, _expected;
        private readonly List<int> _callbacks = new List<int>();
        private const string Editing = "Assets/Editor/EmberEditingTemplate.json";
        private const string Deployed = "Assets/Editor/EmberDeployedTemplates.json";
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [StructLayout(LayoutKind.Sequential)] private struct Information
        {
            public uint attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME creation, access, write;
            public uint volume, sizeHigh, sizeLow, links, indexHigh, indexLow;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Information information);
        #endregion

        #region 内部方法
        private string Live(string path) => Path.Combine(_project, path);
        private string Source(string path) => Path.Combine(_source, path);
        private static void Put(string path, string value)
        { D.CreateDirectory(Path.GetDirectoryName(path)); F.WriteAllText(path, value); }
        private void Remove(string path)
        {
            Assert.IsTrue(Path.GetFullPath(path).StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            if (D.Exists(path)) D.Delete(path, true); else if (F.Exists(path)) F.Delete(path);
        }
        private static SafeFileHandle Open(string path, uint share = 3)
        {
            var handle = CreateFileW(@"\\?\" + Path.GetFullPath(path), 0x100081, share, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            if (handle.IsInvalid) { int error = Marshal.GetLastWin32Error(); handle.Dispose(); throw new Win32Exception(error, path); }
            return handle;
        }
        private static string Identity(string path)
        {
            using var held = Open(path, 7);
            if (!GetFileInformationByHandle(held, out var info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return info.volume + ":" + info.indexHigh + ":" + info.indexLow;
        }
        private void SkillSource(bool next)
        {
            string root = Source(EmberAISkillInstaller.TemplateSourceDirectory);
            if (D.Exists(root)) Remove(root);
            string[] ids = { "ember-keep", next ? "ember-added" : "ember-old" };
            foreach (string id in ids)
                Put(Path.Combine(root, id, "SKILL.md"), "---\nname: " + id + "\ndescription: isolated load fixture\n---\n" + (next ? "new" : "old") + "\r\nliteral v0.1.0 (framework v0.2.0)");
            Put(Path.Combine(root, "ember-keep/Ghost.meta"), "fileFormatVersion: 2\nguid: 042db65d59944445bd9ef6d9379bf345\nfolderAsset: yes\n");
            D.CreateDirectory(Path.Combine(root, "ember-keep/PhysicalEmpty"));
            Put(Path.Combine(root, "catalog.json"), "{\"schemaVersion\":2,\"skills\":[" + string.Join(",", ids.Select(id =>
                "{\"id\":\"" + id + "\",\"templateId\":\"fixture\",\"minimumFrameworkVersion\":\"0.1.0\",\"minimumTemplateVersion\":\"0.1.0\"}")) + "]}");
        }
        private void Plan(string version = "1.1.0")
        {
            foreach (string file in D.GetFiles(_source, "*", SearchOption.AllDirectories).Where(p => !p.EndsWith(".meta")))
                if (!F.Exists(file + ".meta")) Put(file + ".meta", "fileFormatVersion: 2\nguid: " + Guid.NewGuid().ToString("N") + "\n");
            foreach (string directory in D.GetDirectories(_source, "*", SearchOption.AllDirectories))
                if (!F.Exists(directory + ".meta")) Put(directory + ".meta", "fileFormatVersion: 2\nguid: " + Guid.NewGuid().ToString("N") + "\nfolderAsset: yes\n");
            string hash = EmberProjectSetup.ComputeTemplateContentHash(_source);
            _info = new TemplateInfo { schemaVersion = 2, id = "fixture", version = version, frameworkVersion = "0.28.0", contentHash = hash, versionedContentHash = hash };
            _preview = EmberAISkillInstaller.PreviewTemplateSkills(_project, _source,
                new EmberAISkillInstaller.TemplateContext(_info.id, version, hash, "fixture", "0.28.0", true, false));
            EmberAISkillInstaller.BindTemplateIdentityRecord(_preview, Editing);
            EmberAISkillInstaller.BindTemplateIdentityRecord(_preview, Deployed);
        }
        private string[] ProtectedRoots() => new[] { Live("Assets"), Live(".agents"), Live("ProjectSettings") };
        private void Freeze()
        {
            _before = ProtectedRoots().Select(EmberTemplateRawTree.Capture).ToArray();
            Put(Path.Combine(_root, "evidence/before-raw.json"), Newtonsoft.Json.JsonConvert.SerializeObject(_before.Select(t => t.Nodes).ToArray(), Newtonsoft.Json.Formatting.Indented));
        }
        private void Restored()
        { for (int i = 0; i < _before.Length; i++) _before[i].Verify(ProtectedRoots()[i]); }
        private static object ErrorGraph(Exception error) => ErrorGraph(error, new HashSet<Exception>());
        private static object ErrorGraph(Exception error, HashSet<Exception> seen)
        {
            if (!seen.Add(error)) return new { reference = error.GetType().FullName + ":" + error.Message };
            var data = new Dictionary<string, object>();
            foreach (object key in error.Data.Keys)
                data[key.ToString()] = error.Data[key] is Exception nested ? ErrorGraph(nested, seen) : error.Data[key]?.ToString();
            IEnumerable<Exception> children = error is AggregateException aggregate ? aggregate.InnerExceptions
                : error.InnerException == null ? Enumerable.Empty<Exception>() : new[] { error.InnerException };
            return new { type = error.GetType().FullName, error.Message, error.StackTrace, error.HResult,
                data, inner = children.Select(e => ErrorGraph(e, seen)).ToArray() };
        }
        private Exception Failure(Action action)
        {
            var error = Assert.Catch<Exception>(() => action());
            Put(Path.Combine(_root, "evidence/exception.json"), Newtonsoft.Json.JsonConvert.SerializeObject(ErrorGraph(error), Newtonsoft.Json.Formatting.Indented));
            TestContext.Out.WriteLine("Expected negative: " + Newtonsoft.Json.JsonConvert.SerializeObject(ErrorGraph(error)));
            return error;
        }
        private int Commit(Action<int> fault = null, Action<EmberTemplateCommitOptions> configure = null)
        {
            var previousStages = D.Exists(Live(".utmp/ember-ai-skills")) ? D.GetDirectories(Live(".utmp/ember-ai-skills")) : Array.Empty<string>();
            return EmberProjectSetup.CommitConsumerTemplateReplacement(_project, _source, _info, _preview,
                i => { _callbacks.Add(i); fault?.Invoke(i); }, options =>
                {
                    _options = options;
                    Assert.AreEqual(5, options.DataTargetCount);
                    _expected = Roots.Select(p => EmberTemplateRawTree.Capture(Path.Combine(options.StageRoot, "Assets", p))).ToArray();
                    Put(Path.Combine(_root, "evidence/stage-projection.json"), Newtonsoft.Json.JsonConvert.SerializeObject(
                        _expected.Select(t => t.Nodes).ToArray(), Newtonsoft.Json.Formatting.Indented));
                    // Verify raw/physical clone against the actual installer candidates before caller commit.
                    var installer = D.GetDirectories(Live(".utmp/ember-ai-skills")).Except(previousStages).SingleOrDefault();
                    if (installer != null)
                    {
                        var candidates = D.Exists(Path.Combine(installer, "incoming")) ? D.GetDirectories(Path.Combine(installer, "incoming")).ToList() : new List<string>();
                        candidates.Add(Path.Combine(installer, "state.json"));
                        var originals = candidates.Select(EmberTemplateRawTree.Capture).ToArray();
                        var cloned = D.GetFileSystemEntries(Path.Combine(options.StageRoot, "PreparedSkills"));
                        Assert.AreEqual(originals.Length, cloned.Length);
                        foreach (string clone in cloned)
                        {
                            var tree = EmberTemplateRawTree.Capture(clone);
                            Assert.IsTrue(originals.Any(t => t.Nodes.SequenceEqual(tree.Nodes)), "Strict raw clone " + clone);
                            if (F.Exists(Path.Combine(clone, "Ghost.meta"))) Assert.IsFalse(D.Exists(Path.Combine(clone, "Ghost")));
                        }
                        // Installer user backups remain owned by the installer, outside Load stage.
                        Assert.IsTrue(D.Exists(Path.Combine(installer, "backup")));
                        Put(Path.Combine(_root, "evidence/installer.json"), installer);
                    }
                    configure?.Invoke(options);
                });
        }
        private void NewProjection()
        {
            for (int i = 0; i < Roots.Length; i++) _expected[i].Verify(Live("Assets/" + Roots[i]));
            var record = JsonUtility.FromJson<DeployedTemplatesData>(F.ReadAllText(Live(Deployed)));
            Assert.AreEqual(_info.id, record.activeTemplateId);
            Assert.AreEqual(_info.version, EmberProjectSetup.ResolveActiveDeployment(record).version);
            Assert.AreEqual(_info.contentHash, EmberProjectSetup.ResolveActiveDeployment(record).contentHash);
            Assert.IsFalse(F.Exists(Live(Editing)));
            Assert.AreEqual("unmanaged", F.ReadAllText(Live("Assets/Personal/keep.bin")));
            Assert.AreEqual("personal", F.ReadAllText(Live(".agents/skills/personal/SKILL.md")));
            var baseline = JsonUtility.FromJson<TemplateInfo>(F.ReadAllText(Live("ProjectSettings/EmberTemplateBaseline~/template.json")));
            Assert.AreEqual(_info.version, baseline.version); Assert.AreEqual(_info.contentHash, baseline.contentHash);
            Assert.AreEqual(_info.contentHash, EmberProjectSetup.ComputeTemplateContentHash(Live("ProjectSettings/EmberTemplateBaseline~/Assets")));
            foreach (string relative in Roots.Select(r => r + ".meta").Concat(new[] { "Ember.meta" }))
                _sidecars[relative].Verify(Live("Assets/" + relative));
            string state = F.ReadAllText(Live(".agents/ember-ai-skills.json"));
            StringAssert.Contains(_info.contentHash, state);
            if (D.Exists(Source(EmberAISkillInstaller.TemplateSourceDirectory)))
            { StringAssert.Contains("deployed", state); StringAssert.Contains("template", state); }
            if (_options != null) Assert.IsTrue(_options.FilesCommitted);
            Put(Path.Combine(_root, "evidence/after-raw.json"), Newtonsoft.Json.JsonConvert.SerializeObject(
                ProtectedRoots().Select(p => EmberTemplateRawTree.Capture(p).Nodes).ToArray(), Newtonsoft.Json.Formatting.Indented));
        }
        private Dictionary<string, EmberTemplateRawTree> _sidecars;
        private void WindowsOnly() { if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows native handle evidence only."); }
        private void Save(string name, object value) => Put(Path.Combine(_root, "evidence/" + name + ".json"),
            Newtonsoft.Json.JsonConvert.SerializeObject(value, Newtonsoft.Json.Formatting.Indented));
        private void CaptureSidecars() => _sidecars = Roots.Select(r => r + ".meta").Concat(new[] { "Ember.meta" })
            .ToDictionary(r => r, r => EmberTemplateRawTree.Capture(Live("Assets/" + r)));

        private static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
            Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        private static string[] RawRows(string path) => EmberTemplateRawTree.Capture(path).Nodes.Select(p => p.Key + "\t" + p.Value).ToArray();
        private sealed class RecoveryExpected
        {
            public int logical;
            public string destination, staged;
            public string[] oldRaw, expectedRaw;
        }
        private RecoveryExpected CaptureRecoveryExpected(int logical, string destination)
        {
            string staged;
            if (logical < Roots.Length)
            {
                string liveRoot = Path.GetFullPath(Live("Assets/" + Roots[logical]));
                string relative = Path.GetFullPath(destination).Substring(liveRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                staged = Path.Combine(_options.StageRoot, "Assets", Roots[logical], relative);
            }
            else staged = Path.Combine(_options.StageRoot, logical == 5 ? "deployment.json" : logical == 6 ? "Baseline" : "PreparedSkills/" + (logical - 7));
            return new RecoveryExpected { logical = logical, destination = destination, staged = staged,
                oldRaw = RawRows(destination), expectedRaw = RawRows(staged) };
        }
        private static void VerifyReceiptObservation(Newtonsoft.Json.Linq.JToken node, string pathField, string existsField, string rawField, string errorField)
        {
            string path = (string)node[pathField];
            Assert.AreEqual(F.Exists(path) || D.Exists(path), (bool)node[existsField], path);
            string[] actual = null; Exception readError = null;
            try { actual = RawRows(path); } catch (Exception error) { readError = error; }
            if (readError == null)
            {
                Assert.IsTrue(string.IsNullOrEmpty((string)node[errorField]), path);
                CollectionAssert.AreEqual(actual, node[rawField].ToObject<string[]>(), path);
            }
            else
            {
                StringAssert.Contains(readError.GetType().FullName, (string)node[errorField]);
                StringAssert.Contains(readError.Message, (string)node[errorField]);
                Assert.IsTrue(node[rawField].Type == Newtonsoft.Json.Linq.JTokenType.Null);
            }
        }
        #endregion

        #region 外部方法
        [SetUp] public void SetUp()
        {

            _callbacks.Clear(); _options = null; _expected = null; _before = null;
            _root = Path.Combine(Path.GetFullPath("Library"), "EmberReplacementCommitTests-" + Guid.NewGuid().ToString("N"));
            _project = Path.Combine(_root, "Project"); _source = Path.Combine(_root, "Source/Assets");
            foreach (string root in Roots)
            {
                Put(Source(root + "/same.txt"), "same"); Put(Source(root + "/change.txt"), "old:" + root);
                F.WriteAllBytes(Source(root + "/change.txt"), new System.Text.UTF8Encoding(true).GetPreamble()
                    .Concat(System.Text.Encoding.UTF8.GetBytes("old:" + root + "\r\n")).ToArray());
                Put(Live("Assets/" + root + ".meta"), "fileFormatVersion: 2\nguid: " + Guid.NewGuid().ToString("N") + "\nfolderAsset: yes\n");
            }
            Put(Source("Game/OldOnly/Deep/leaf.bin"), "old-leaf");
            Put(Source("Game/Levels/Common/Deep/same.bin"), "same-deep");
            F.WriteAllBytes(Source("Game/bytes.bin"), new byte[] { 0, 255, 1, 128, 13, 10 });
            Put(Source("Game/marker.cs"), "// Generated by Ember Setup v0.1.0 (framework v0.2.0) — framework\r\nclass Example {}\r\n");
            Put(Live("Assets/Ember.meta"), "fileFormatVersion: 2\nguid: " + Guid.NewGuid().ToString("N") + "\nfolderAsset: yes\n");
            Put(Live("Assets/Personal/keep.bin"), "unmanaged");
            Put(Live(".agents/skills/personal/SKILL.md"), "personal");
            Put(Live(Deployed), "{\"records\":[]}");
            Put(Live("ProjectSettings/EmberTemplateBaseline~/keep.bin"), "baseline");
            SkillSource(false); Plan("1.0.0");
            // Establish the old consumer identity through the unchanged default transaction.
            EmberProjectSetup.CommitTemplateDeployment(_project, _source, _info, true, _preview, editing: false);
            foreach (string root in Roots) Put(Source(root + "/change.txt"), "new:" + root);
            F.WriteAllBytes(Source("Game/bytes.bin"), new byte[] { 0, 255, 2, 128, 10 });
            Remove(Source("Game/OldOnly")); Remove(Source("Game/OldOnly.meta"));
            SkillSource(true);
            Plan(); Freeze(); CaptureSidecars();
        }
        [TearDown] public void TearDown()
        {
            // These tiny GUID-owned trees are task evidence, including installer backups and retained Recovery.
            if (_root == null) return;
            Assert.IsTrue(Path.GetFileName(_root).StartsWith("EmberReplacementCommitTests-", StringComparison.Ordinal));
            TestContext.Out.WriteLine("Consumer replacement fixture evidence: " + _root);
        }


        [TestCase(7u)] [TestCase(3u)]
        public void ConsumerReplacement_DeepCommonDirectoryHandle_CommitsFormalProjection(uint share)
        {
            WindowsOnly();
            string common = Live("Assets/Game/Levels/Common/Deep"), game = Live("Assets/Game"), same = Path.Combine(common, "same.bin");
            string[] ids = { Identity(game), Identity(common), Identity(same) };
            using var held = Open(common, share);
            var negative = Failure(() => D.Move(game, game + ".negative"));
            Save("native-negative", new { access = "0x100081", share, source = game, destination = game + ".negative", negative.HResult,
                nativeCode = negative.HResult & 0xffff, identity = ids });
            Assert.AreEqual(5, negative.HResult & 0xffff); Restored();
            Commit(); NewProjection();
            CollectionAssert.AreEqual(ids, new[] { Identity(game), Identity(common), Identity(same) });
            Assert.IsTrue(GetFileInformationByHandle(held, out _));
            Assert.IsFalse(D.Exists(Live("Assets/Game/OldOnly")));
            Save("native-success", new { access = "0x100081", share, identity = ids, _options.Summary, _options.FilesCommitted });
        }

        [Test] public void ConsumerReplacement_FullProjection_RemovesExtrasAndPreservesGuids()
        {
            Put(Live("Assets/Game/extra/extra.bin"), "extra");
            Put(Source("Game/new.bin"), "new"); Plan(); Freeze();
            Commit(); NewProjection();
            Assert.IsFalse(D.Exists(Live("Assets/Game/extra")));
            Assert.IsFalse(D.Exists(Live(".agents/skills/ember-old")));
            Assert.IsTrue(D.Exists(Live(".agents/skills/ember-added")));
            StringAssert.Contains("v1.1.0 (framework v0.28.0)", F.ReadAllText(Live("Assets/Game/marker.cs")));
            Assert.AreEqual(F.ReadAllText(Source("Game/marker.cs")), F.ReadAllText(Live("ProjectSettings/EmberTemplateBaseline~/Assets/Game/marker.cs")));
            Assert.AreEqual(F.ReadAllBytes(Source(EmberAISkillInstaller.TemplateSourceDirectory + "/ember-keep/SKILL.md")),
                F.ReadAllBytes(Live("Assets/" + EmberAISkillInstaller.TemplateSourceDirectory + "/ember-keep/SKILL.md")));
        }

        [TestCase("physicalEmpty")] [TestCase("folderMetaOnly")] [TestCase("fileDirectoryChange")] [TestCase("absentRoots")]
        public void ConsumerReplacement_Topology_UsesFormalBoundary(string kind)
        {
            if (kind == "physicalEmpty") D.CreateDirectory(Source("Game/PhysicalEmpty"));
            if (kind == "folderMetaOnly") Put(Source("Game/Virtual.meta"), "guid: " + Guid.NewGuid().ToString("N") + "\nfolderAsset: yes\n");
            if (kind == "fileDirectoryChange")
            {
                Put(Live("Assets/Game/shape"), "file"); Put(Source("Game/shape/inside.bin"), "directory");
                Put(Live("Assets/Game/reverse/inside.bin"), "directory"); Put(Source("Game/reverse"), "file");
            }
            if (kind == "absentRoots") foreach (string root in Roots) { Remove(Source(root)); Remove(Source(root + ".meta")); }
            Plan(); Freeze(); Commit(); NewProjection();
            if (kind == "physicalEmpty") Assert.AreEqual(0, D.GetFileSystemEntries(Live("Assets/Game/PhysicalEmpty")).Length);
            if (kind == "folderMetaOnly") Assert.IsTrue(D.Exists(Live("Assets/Game/Virtual")));
            if (kind == "absentRoots") Assert.IsTrue(Roots.All(r => !D.Exists(Live("Assets/" + r))));
        }

        [TestCase("externalAsset")] [TestCase("rootSidecar")] [TestCase("duplicateIncoming")] [TestCase("orphanMeta")]
        public void ConsumerReplacement_GuidOrMetadataConflict_BlocksBeforeWrite(string kind)
        {
            string guid = Guid.NewGuid().ToString("N"); Put(Source("Game/change.txt.meta"), "guid: " + guid + "\n");
            if (kind == "externalAsset" || kind == "rootSidecar")
                Put(Live(kind == "rootSidecar" ? "Assets/Game.meta" : "Assets/Personal/keep.bin.meta"), "guid: " + guid + "\n" + (kind == "rootSidecar" ? "folderAsset: yes\n" : ""));
            else Put(Source(kind == "orphanMeta" ? "Game/orphan.meta" : "Game/same.txt.meta"), "guid: " + guid + "\n");
            Plan(); Freeze(); Failure(() => Commit()); Restored();
        }

        [TestCase("removedSubtree")] [TestCase("renamedSubtree")] [TestCase("caseOnlyRootSwap")]
        public void ConsumerReplacement_RequiredDirectoryMoveLock_FailsAccurately(string kind)
        {
            WindowsOnly(); string heldPath = Live("Assets/Game/OldOnly/Deep");
            if (kind == "renamedSubtree") Put(Source("Game/Renamed/Deep/leaf.bin"), "old-leaf");
            if (kind == "caseOnlyRootSwap") { Put(Live("Assets/Game/Upper.bin"), "case"); Put(Source("Game/upper.bin"), "case"); heldPath = Live("Assets/Game/Levels/Common/Deep"); }
            Plan(); Freeze(); string identity = Identity(heldPath);
            using var held = Open(heldPath);
            var error = Failure(() => Commit()); Restored();
            Assert.AreEqual("BeforeBackup", error.Data["EmberCommitPhase"]);
            Assert.IsNotNull(error.Data["EmberMoveSource"]); Assert.IsNotNull(error.Data["EmberMoveDestination"]);
            Assert.AreEqual(false, error.Data["EmberFilesCommitted"]); Assert.AreEqual(true, error.Data["EmberRollbackCompleted"]);
            Assert.AreEqual(identity, Identity(heldPath));
            if (kind == "caseOnlyRootSwap") StringAssert.Contains("CaseOnlyRequiresLegacyRootSwap", _options.Summary);
        }

        [TestCase("BeforeBackup")] [TestCase("AfterBackup")] [TestCase("BeforePlace")] [TestCase("AfterPlace")] [TestCase("Validate")]
        public void ConsumerReplacement_PhysicalFault_RestoresRawAndIdentity(string phase)
        {
            string common = Live("Assets/Game/Levels/Common/Deep");
            string identity = Application.platform == RuntimePlatform.WindowsEditor ? Identity(common) : null;
            bool hit = false; int seen = 0;
            Failure(() => Commit(configure: o => o.Hook = (p, l, i, path) =>
            { if (p.ToString() == phase && ++seen == 2) { hit = true; throw new IOException("physical fault " + phase); } }));
            Assert.IsTrue(hit); Restored(); Assert.IsTrue(_options.RollbackCompleted); Assert.IsFalse(_options.FilesCommitted);
            Assert.IsFalse(D.Exists(_options.StageRoot));
            if (identity != null) Assert.AreEqual(identity, Identity(common));
        }

        [TestCase("businessLast")] [TestCase("deploymentRecord")] [TestCase("baseline")] [TestCase("skillFirst")] [TestCase("skillStateLast")]
        public void ConsumerReplacement_LogicalFault_RestoresBusinessRecordBaselineAndSkills(string boundary)
        {
            int index = -1;
            Failure(() => Commit(i => { if (i == index) throw new IOException("logical " + boundary + " " + index); }, o =>
            {
                int[] prepared = D.GetFileSystemEntries(Path.Combine(o.StageRoot, "PreparedSkills")).Select(p => int.Parse(Path.GetFileName(p))).OrderBy(i => i).ToArray();
                index = boundary == "businessLast" ? 4 : boundary == "deploymentRecord" ? 5 : boundary == "baseline" ? 6
                    : 7 + (boundary == "skillFirst" ? prepared.First() : prepared.Last());
                Save("logical-target", new { boundary, index, prepared });
            }));
            Assert.Contains(index, _callbacks); Restored(); Assert.IsTrue(_options.RollbackCompleted);
        }

        [TestCase("osRestoreDenied")] [TestCase("foreignDestination")]
        public void ConsumerReplacement_RecoveryFailure_RetainsStageAndAccurateReceipt(string kind)
        {
            if (kind == "osRestoreDenied") WindowsOnly();
            SafeFileHandle held = null;
            int hits = 0, hitLogical = -1, hitPhysical = -1;
            string hitPath = null;
            var expected = new Dictionary<int, RecoveryExpected>();
            try
            {
                var error = Failure(() => Commit(configure: o => o.Hook = (phase, logical, physical, path) =>
                {
                    if (phase == TemplateCommitPhase.BeforeBackup) expected.Add(physical, CaptureRecoveryExpected(logical, path));
                    if (phase == TemplateCommitPhase.AfterPlace && SamePath(path, Live("Assets/Game/change.txt")))
                    {
                        hits++; hitLogical = logical; hitPhysical = physical; hitPath = path;
                        Assert.AreEqual(0, logical); Assert.GreaterOrEqual(physical, 0);
                        Save("recovery-injection", new { phase = phase.ToString(), logical, physical, path, hits, kind, expected });
                        if (kind == "foreignDestination") Put(path, "foreign-do-not-delete");
                        else held = Open(path, 1);
                        throw new IOException("primary injected");
                    }
                }));
                Assert.AreEqual(1, hits); Assert.AreEqual(0, hitLogical); Assert.GreaterOrEqual(hitPhysical, 0);
                Assert.IsTrue(SamePath(hitPath, Live("Assets/Game/change.txt")));
                Assert.IsFalse(_options.FilesCommitted); Assert.IsTrue(_options.RollbackAttempted); Assert.IsFalse(_options.RollbackCompleted);
                Assert.IsTrue(_options.RetainStage); Assert.IsTrue(D.Exists(_options.StageRoot));
                string receipt = _options.RecoveryReceiptPath;
                Assert.IsTrue(F.Exists(receipt));
                var json = Newtonsoft.Json.Linq.JObject.Parse(F.ReadAllText(receipt));
                Assert.AreEqual(false, (bool)json["filesCommitted"]); Assert.AreEqual(false, (bool)json["rollbackCompleted"]);
                StringAssert.Contains("primary injected", error.ToString()); StringAssert.Contains("AggregateException", error.ToString());
                Assert.IsTrue(json["nodes"].Any(n => (bool)n["backupRestored"]));
                Assert.IsTrue(json["nodes"].Any(n => (bool)n["backupCreated"] && (bool)n["backupExists"]));
                Assert.AreEqual(expected.Count, json["nodes"].Count());
                foreach (var node in json["nodes"])
                {
                    int physical = (int)node["physical"], logical = (int)node["logical"];
                    var before = expected[physical];
                    Assert.AreEqual(before.logical, logical); Assert.IsTrue(SamePath(before.destination, (string)node["destination"]));
                    Assert.IsTrue(SamePath(before.staged, (string)node["staged"]));
                    CollectionAssert.AreEqual(before.oldRaw, node["oldRaw"].ToObject<string[]>());
                    CollectionAssert.AreEqual(before.expectedRaw, node["expectedRaw"].ToObject<string[]>());
                    VerifyReceiptObservation(node, "staged", "stagedExists", "currentStagedRaw", "stagedReadError");
                    VerifyReceiptObservation(node, "destination", "destinationExists", "currentDestinationRaw", "destinationReadError");
                    VerifyReceiptObservation(node, "backup", "backupExists", "currentBackupRaw", "backupReadError");
                    if ((bool)node["backupExists"]) CollectionAssert.AreEqual(before.oldRaw, RawRows((string)node["backup"]));
                    if ((bool)node["backupRestored"]) { Assert.IsFalse((bool)node["backupExists"]); CollectionAssert.AreEqual(before.oldRaw, RawRows(before.destination)); }
                    if ((bool)node["stagedExists"]) CollectionAssert.AreEqual(before.expectedRaw, RawRows(before.staged));
                    if (logical >= 5)
                    {
                        Assert.AreEqual(before.oldRaw.Length != 0, (bool)node["backupRestored"], "Auxiliary old identity restored or originally missing: " + before.destination);
                        CollectionAssert.AreEqual(before.oldRaw, RawRows(before.destination));
                    }
                    if (physical == hitPhysical)
                    {
                        Assert.IsTrue((bool)node["newContentPlaced"]); Assert.IsFalse((bool)node["newContentRemoved"]);
                        Assert.IsTrue((bool)node["backupExists"]); Assert.IsFalse((bool)node["backupRestored"]);
                        if (kind == "osRestoreDenied") CollectionAssert.AreEqual(before.expectedRaw, RawRows(before.destination));
                    }
                }
                string token = Path.GetFileNameWithoutExtension(receipt).Substring("commit-recovery-".Length);
                Assert.AreEqual(32, token.Length); Assert.AreEqual(token, F.ReadAllText(Path.Combine(_options.StageRoot, "Recovery~/.ember-owner")));
                _before[1].Verify(Live(".agents")); _before[2].Verify(Live("ProjectSettings"));
                var remaining = EmberTemplateRawTree.Capture(Live("Assets"));
                CollectionAssert.AreEqual(_before[0].Nodes.Where(n => n.Key != "Game/change.txt"), remaining.Nodes.Where(n => n.Key != "Game/change.txt"));
                Assert.IsTrue(json["errors"].Any(e => (string)e["phase"] == "AfterPlace" && (int)e["physical"] == hitPhysical && (int)e["logical"] == hitLogical));
                Assert.IsTrue(json["errors"].Any(e => (string)e["phase"] == "Rollback" && SamePath((string)e["path"], hitPath)));
                if (kind == "osRestoreDenied")
                    Assert.IsTrue(json["errors"].Any(e => (string)e["phase"] == "Rollback" && ((int)e["nativeCode"] == 5 || (int)e["nativeCode"] == 32)));
                Save("recovery-receipt-crosschecked", json);
                if (kind == "foreignDestination") Assert.AreEqual("foreign-do-not-delete", F.ReadAllText(Live("Assets/Game/change.txt")));
                Save("recovery", new { stage = _options.StageRoot, receipt });
            }
            finally { held?.Dispose(); }
        }

        [Test] public void ConsumerReplacement_CleanupFailure_ReturnsCommittedWithRecovery()
        {
            Commit(configure: o => o.Hook = (phase, l, p, path) => { if (phase == TemplateCommitPhase.Cleanup) throw new IOException("cleanup injected"); });
            NewProjection(); Assert.IsTrue(_options.RetainStage); Assert.IsFalse(_options.RollbackAttempted);
            Assert.AreEqual("pending", _options.CleanupStatus); Assert.IsTrue(F.Exists(_options.RecoveryReceiptPath));
            StringAssert.Contains("\"filesCommitted\": true", F.ReadAllText(_options.RecoveryReceiptPath));
        }

        [Test] public void ConsumerReplacement_Restage_PreservesRawTopologyAndInstallerBackups()
        { Commit(); NewProjection(); Assert.IsFalse(D.Exists(Live(".agents/skills/ember-old"))); }

        [TestCase("sourceNormalizedBytes")] [TestCase("previewOwnerState")]
        public void ConsumerReplacement_StaleInput_RejectsRawDrift(string input)
        {
            string file = input == "sourceNormalizedBytes" ? Source("Game/marker.cs") : Live(".agents/ember-ai-skills.json");
            Failure(() => Commit(configure: o => o.Hook = (phase, l, p, path) =>
            { if (phase == TemplateCommitPhase.Plan) Put(file, F.ReadAllText(file).Replace("\r\n", "\n") + (input == "previewOwnerState" ? " " : "")); }));
            // Deliberate external state drift is preserved, not overwritten by a rejected plan.
            if (input == "sourceNormalizedBytes") Restored();
            else { _before[0].Verify(Live("Assets")); _before[2].Verify(Live("ProjectSettings")); }
            Assert.IsFalse(_options.RollbackAttempted); Assert.IsFalse(_options.FilesCommitted);
        }

        [TestCase("editingPreview")] [TestCase("independentUpdate")]
        public void ConsumerReplacement_LifecycleGuard_RejectsOtherIntent(string kind)
        {
            var preview = EmberAISkillInstaller.PreviewTemplateSkills(_project, _source,
                new EmberAISkillInstaller.TemplateContext(_info.id, _info.version, _info.contentHash, _info.id, "0.28.0", true,
                    kind == "editingPreview", "1.0.0", JsonUtility.FromJson<DeployedTemplatesData>(F.ReadAllText(Live(Deployed))).records[0].contentHash,
                    kind == "independentUpdate"));
            Failure(() => EmberProjectSetup.CommitConsumerTemplateReplacement(_project, _source, _info, preview)); Restored();
        }

        [TestCase("buildSettings")] [TestCase("sceneMapping")] [TestCase("refresh")] [TestCase("openScene")]
        public void ConsumerReplacement_PostprocessFailure_ReportsCommittedWithoutReplay(string step)
        {
            Commit(); int committedCallbacks = _callbacks.Count;
            var original = new IOException("postprocess injected");
            var error = Failure(() => EmberProjectSetup.RunReplacementPostprocess(() => throw original, step, _info, _options, step == "openScene" ? "fixture.unity" : null));
            NewProjection(); Assert.AreSame(original, error.InnerException); Assert.AreEqual(true, error.Data["EmberFilesCommitted"]);
            Assert.AreEqual(step, error.Data["EmberPostprocessStep"]); Assert.AreEqual(committedCallbacks, _callbacks.Count);
            if (step == "openScene") Assert.AreEqual("fixture.unity", error.Data["EmberScenePath"]);
        }

        [Test] public void ConsumerReplacement_PlatformPolicy_SelectsExplicitStrategy()
        {
            Assert.AreEqual(TemplateCommitStrategy.PreserveCommonDirectories, EmberTemplateCommitOptions.ConsumerStrategy(RuntimePlatform.WindowsEditor));
            Assert.AreEqual(TemplateCommitStrategy.ReplaceRoots, EmberTemplateCommitOptions.ConsumerStrategy(RuntimePlatform.LinuxEditor));
            Assert.AreEqual(TemplateCommitStrategy.ReplaceRoots, EmberTemplateCommitOptions.ConsumerStrategy(RuntimePlatform.OSXEditor));
            Assert.AreEqual(Application.platform == RuntimePlatform.WindowsEditor, EmberTemplateCommitOptions.ForWindows(_root, 5) != null);
        }

        [TestCase(false)] [TestCase(true)]
        public void ConsumerReplacement_ReplaceRootsBranch_CommitsOrRollsBack(bool fault)
        {
            Action action = () => Commit(i => { if (fault && i == 6) throw new IOException("root branch injected"); },
                o => o.Strategy = TemplateCommitStrategy.ReplaceRoots);
            if (fault) { Failure(action); Restored(); } else { action(); NewProjection(); }
            StringAssert.StartsWith("ReplaceRoots", _options.Summary);
        }

        [Test] public void ConsumerReplacement_FormalReplaceCaller_UsesConsumerPolicy()
        {
            WindowsOnly();
            Remove(Source(EmberAISkillInstaller.TemplateSourceDirectory)); Remove(Source(EmberAISkillInstaller.TemplateSourceDirectory + ".meta"));
            Plan(); EmberProjectSetup.CommitTemplateDeployment(_project, _source, _info, true, _preview);
            Plan(); Assert.AreEqual(0, _preview.Differences.Count, "Formal caller must not encounter a skills confirmation.");
            _expected = Roots.Select(r => EmberTemplateRawTree.Capture(Live("Assets/" + r))).ToArray();
            Put(Live("Assets/Game/local.bin"), "local-extra"); Put(Live("Assets/Game/change.txt"), "local"); Freeze(); CaptureSidecars();
            string directory = Live("Assets/Game/Levels/Common/Deep"), identity = Identity(directory);
            using var held = Open(directory);
            EmberProjectSetup.ReplaceManagedDirectoriesFromTemplate(_project, _source, _info);
            NewProjection();
            Assert.AreEqual(identity, Identity(directory)); Assert.IsFalse(F.Exists(Live("Assets/Game/local.bin")));
            Assert.AreEqual("new:Game", F.ReadAllText(Live("Assets/Game/change.txt"))); Assert.IsFalse(F.Exists(Live(Editing)));
        }
        #endregion
    }
}
