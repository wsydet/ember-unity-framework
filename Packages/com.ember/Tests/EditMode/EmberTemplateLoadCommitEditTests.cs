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
    public sealed class EmberTemplateLoadCommitEditTests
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
            var handle = CreateFileW(@"\\?\" + Path.GetFullPath(path), 0x80000000, share, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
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
                Put(Path.Combine(root, id, "SKILL.md"), "---\nname: " + id + "\ndescription: isolated load fixture\n---\n" + (next ? "new" : "old"));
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
                new EmberAISkillInstaller.TemplateContext(_info.id, version, hash, "fixture", "0.28.0", true, true));
            EmberAISkillInstaller.BindTemplateIdentityRecord(_preview, Editing);
            EmberAISkillInstaller.BindTemplateIdentityRecord(_preview, Deployed);
        }
        private string[] ProtectedRoots() => new[] { Live("Assets"), Live(".agents"), Live("ProjectSettings") };
        private void Freeze() => _before = ProtectedRoots().Select(EmberTemplateRawTree.Capture).ToArray();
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
            return EmberProjectSetup.CommitTemplateDeployment(_project, _source, _info, true, _preview,
                i => { _callbacks.Add(i); fault?.Invoke(i); }, true, true, options =>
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
            var editing = JsonUtility.FromJson<EditingTemplateRecord>(F.ReadAllText(Live(Editing)));
            Assert.AreEqual(_info.contentHash, editing.contentHash);
            Assert.AreEqual(_info.version, editing.templateVersion);
            Assert.AreEqual("unmanaged", F.ReadAllText(Live("Assets/Personal/keep.bin")));
            Assert.AreEqual("personal", F.ReadAllText(Live(".agents/skills/personal/SKILL.md")));
            Assert.AreEqual("baseline", F.ReadAllText(Live("ProjectSettings/EmberTemplateBaseline~/keep.bin")));
            Assert.AreEqual("{\"records\":[]}", F.ReadAllText(Live(Deployed)));
            foreach (string root in Roots) Assert.AreEqual("root-meta:" + root, F.ReadAllText(Live("Assets/" + root + ".meta")));
            Assert.AreEqual("ember-meta", F.ReadAllText(Live("Assets/Ember.meta")));
        }
        #endregion

        #region 外部方法
        [SetUp] public void SetUp()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows formal Load opt-in.");
            _callbacks.Clear(); _options = null; _expected = null; _before = null;
            _root = Path.Combine(Path.GetFullPath("Library"), "EmberLoadCommitTests-" + Guid.NewGuid().ToString("N"));
            _project = Path.Combine(_root, "Project"); _source = Path.Combine(_root, "Source/Assets");
            foreach (string root in Roots)
            {
                Put(Source(root + "/same.txt"), "same"); Put(Source(root + "/change.txt"), "old:" + root);
                Put(Live("Assets/" + root + ".meta"), "root-meta:" + root);
            }
            Put(Source("Game/OldOnly/leaf.bin"), "old-leaf");
            Put(Live("Assets/Ember.meta"), "ember-meta");
            Put(Live("Assets/Personal/keep.bin"), "unmanaged");
            Put(Live(".agents/skills/personal/SKILL.md"), "personal");
            Put(Live(Deployed), "{\"records\":[]}");
            Put(Live("ProjectSettings/EmberTemplateBaseline~/keep.bin"), "baseline");
            SkillSource(false); Plan("1.0.0");
            // The old internal editing route deliberately omits the new opt-in.
            EmberProjectSetup.CommitTemplateDeployment(_project, _source, _info, true, _preview, editing: true);
            if (TestContext.CurrentContext.Test.MethodName != nameof(Load_NoChangeAndAbsentRoots_PreserveLogicalCallbacks))
            {
                foreach (string root in Roots) Put(Source(root + "/change.txt"), "new:" + root);
                Remove(Source("Game/OldOnly")); Remove(Source("Game/OldOnly.meta"));
                SkillSource(true);
            }
            Plan(); Freeze();
        }
        [TearDown] public void TearDown()
        {
            // These tiny GUID-owned trees are task evidence, including installer backups and retained Recovery.
            if (_root == null) return;
            Assert.IsTrue(Path.GetFileName(_root).StartsWith("EmberLoadCommitTests-", StringComparison.Ordinal));
            TestContext.Out.WriteLine("Load caller fixture evidence: " + _root);
        }

        [Test] public void Load_CommonDirectoryLock_ReplacesAllManagedContentAndSkills()
        {
            string common = Live("Assets/Game"), same = Live("Assets/Game/same.txt");
            string[] ids = { Identity(common), Identity(same) };
            using var held = Open(common);
            Failure(() => D.Move(common, common + ".negative")); Restored();
            Commit(); NewProjection();
            CollectionAssert.AreEqual(ids, new[] { Identity(common), Identity(same) });
            Assert.IsFalse(held.IsClosed); Assert.IsTrue(GetFileInformationByHandle(held, out _));
            Assert.IsFalse(D.Exists(Live("Assets/Game/OldOnly")));
            Assert.IsFalse(D.Exists(Live(".agents/skills/ember-old")));
            Assert.AreEqual("new", F.ReadAllText(Live(".agents/skills/ember-added/SKILL.md")).Split('\n').Last());
            Assert.IsFalse(D.Exists(_options.StageRoot));
            CollectionAssert.AreEqual(Enumerable.Range(0, _callbacks.Count), _callbacks);
        }

        [Test] public void Load_ChangedFileLock_RestoresAllTargets()
        {
            using var held = Open(Live("Assets/GameResource/change.txt"));
            Failure(() => Commit()); Restored(); Assert.IsFalse(_options.RetainStage);
            Assert.IsFalse(D.Exists(_options.StageRoot)); Assert.IsFalse(held.IsClosed);
        }

        [Test] public void Load_RemovedDirectoryLock_FailsWithoutDeletingChildren()
        {
            using var held = Open(Live("Assets/Game/OldOnly"));
            Failure(() => Commit()); Restored();
            Assert.AreEqual("old-leaf", F.ReadAllText(Live("Assets/Game/OldOnly/leaf.bin")));
            Assert.IsFalse(D.Exists(_options.StageRoot)); Assert.IsFalse(held.IsClosed);
        }

        [TestCase(0)] [TestCase(4)] [TestCase(5)] [TestCase(-1)]
        public void Load_FaultAtLogicalBoundary_RestoresDataIdentityAndSkills(int boundary)
        {
            int last = -1;
            Failure(() => Commit(i => { if (i == (boundary < 0 ? last : boundary)) throw new IOException("logical fault " + i); },
                o => { last = 6 + int.Parse(Path.GetFileName(D.GetFiles(Path.Combine(o.StageRoot, "PreparedSkills")).Single())); }));
            Restored(); Assert.Contains(boundary < 0 ? last : boundary, _callbacks);
            Assert.IsFalse(D.Exists(_options.StageRoot));
        }

        [TestCase("rollbackForeign")] [TestCase("cleanupFailure")]
        public void Load_CallerFinally_PreservesRecovery(string kind)
        {
            Action<EmberTemplateCommitOptions> configure = o => o.Hook = (phase, logical, physical, path) =>
            {
                if (kind == "cleanupFailure" && phase == TemplateCommitPhase.Cleanup) throw new IOException("cleanup injected");
                if (kind == "rollbackForeign" && phase == TemplateCommitPhase.AfterPlace && Path.GetFullPath(path) == Path.GetFullPath(Live("Assets/Game/change.txt")))
                { Put(path, "foreign-do-not-delete"); throw new IOException("primary injected"); }
            };
            Exception error = null;
            if (kind == "rollbackForeign") error = Failure(() => Commit(configure: configure)); else { Commit(configure: configure); NewProjection(); }
            Assert.IsTrue(_options.RetainStage); Assert.IsTrue(D.Exists(_options.StageRoot));
            string receipt = D.GetFiles(_options.StageRoot, "commit-recovery-*.json").Single();
            StringAssert.Contains("\"oldRaw\"", F.ReadAllText(receipt));
            var files = D.GetFiles(Path.Combine(_options.StageRoot, "Recovery~"), "*", SearchOption.AllDirectories);
            Assert.IsTrue(files.Where(p => !p.EndsWith(".ember-owner")).Any(p => F.ReadAllText(p) == "old:Game"));
            if (error != null)
            {
                StringAssert.Contains("AggregateException", error.ToString());
                Assert.AreEqual("foreign-do-not-delete", F.ReadAllText(Live("Assets/Game/change.txt")));
            }
        }

        [TestCase("unmanagedAsset")] [TestCase("rootMeta")]
        public void Load_ExternalGuidCollision_BlocksBeforeWrite(string kind)
        {
            string guid = Guid.NewGuid().ToString("N");
            Put(Source("Game/change.txt.meta"), "guid: " + guid + "\n");
            Put(Live(kind == "rootMeta" ? "Assets/Game.meta" : "Assets/Personal/keep.bin.meta"), "guid: " + guid + "\n");
            Plan(); Freeze(); Failure(() => Commit()); Restored(); Assert.IsNull(_options);
        }

        [TestCase("caseOnly")] [TestCase("typeAndEmpty")]
        public void Load_Topology_UsesExistingBoundaryPolicy(string kind)
        {
            if (kind == "caseOnly")
            {
                Put(Live("Assets/Game/Upper.txt"), "case"); Put(Source("Game/upper.txt"), "case");
            }
            else
            {
                Put(Live("Assets/Game/shape"), "file"); Put(Source("Game/shape/inside.txt"), "directory");
                Put(Live("Assets/Game/reverse/inside.txt"), "directory"); Put(Source("Game/reverse"), "file");
                D.CreateDirectory(Source("Game/PhysicalEmpty"));
                Put(Source("Game/Virtual.meta"), "guid: " + Guid.NewGuid().ToString("N") + "\nfolderAsset: yes\n");
            }
            Plan(); Freeze(); Commit(); NewProjection();
            if (kind == "caseOnly") StringAssert.Contains("0:CaseOnlyRequiresLegacyRootSwap", _options.Summary);
            else { Assert.IsTrue(D.Exists(Live("Assets/Game/PhysicalEmpty"))); Assert.IsTrue(D.Exists(Live("Assets/Game/Virtual"))); }
        }

        [TestCase("consumerDeploy")] [TestCase("additive")]
        public void Load_ExplicitOptIn_RejectsWrongLifecycle(string kind)
        {
            Failure(() => EmberProjectSetup.CommitTemplateDeployment(_project, _source, _info,
                kind != "additive", _preview, editing: kind != "consumerDeploy", preserveDirectoriesForLoad: true));
            Restored(); Assert.IsFalse(D.Exists(Live("Temp")) && D.GetDirectories(Live("Temp")).Length != 0);
        }

        [Test] public void Load_StaleSkillsPreview_RejectsBeforeWrite()
        {
            string input = Path.Combine(_root, "read-only-input.txt"); Put(input, "original");
            EmberAISkillInstaller.BindReadOnlyInput(_preview, input);
            Failure(() => Commit(configure: o => o.Hook = (phase, logical, physical, path) =>
            { if (phase == TemplateCommitPhase.Plan) Put(input, "changed after restage"); }));
            Restored(); Assert.IsFalse(D.Exists(_options.StageRoot));
            Assert.IsTrue(D.GetFiles(Live(".utmp/ember-ai-skills"), "SKILL.md", SearchOption.AllDirectories).Any(p => p.Contains("backup")));
        }

        [Test] public void Load_NoChangeAndAbsentRoots_PreserveLogicalCallbacks()
        {
            Remove(Source("Resources")); Remove(Source("Resources.meta"));
            Remove(Live("Assets/Resources")); Plan("1.0.0"); Freeze();
            Commit(); NewProjection(); Assert.IsFalse(D.Exists(Live("Assets/Resources")));
            CollectionAssert.IsSubsetOf(new[] { 0, 1, 2, 3, 4, 5 }, _callbacks);
            Assert.IsFalse(D.Exists(_options.StageRoot));
            // The same contract also permits all five roots missing; only the stage Assets container exists.
            foreach (string root in Roots)
            {
                Remove(Source(root)); Remove(Source(root + ".meta"));
                Remove(Live("Assets/" + root));
            }
            Plan("1.0.0"); Freeze(); _callbacks.Clear(); Commit(); NewProjection();
            Assert.IsTrue(_expected.All(t => t.Nodes.Count == 0));
            CollectionAssert.IsSubsetOf(new[] { 0, 1, 2, 3, 4, 5 }, _callbacks);
            Assert.IsFalse(D.Exists(_options.StageRoot));
        }
        #endregion
    }
}
