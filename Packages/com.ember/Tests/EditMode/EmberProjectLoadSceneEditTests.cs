// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.UI.Tests
{
    /// <summary>真实Editor scene夹具；仅模拟自有小场景文件提交，不冒充正式模板Load/编译链。</summary>
    public sealed class EmberProjectLoadSceneEditTests
    {
        private string _root, _folder, _source, _library, _a, _b;
        private SceneSetup[] _original;
        private EmberOperationResult _operation;
        private int _fileCommits;
        private Scene _runnerScene;
        private readonly Dictionary<string, string> _originalFiles = new Dictionary<string, string>();
        private readonly HashSet<string> _ownedHandles = new HashSet<string>();
        private static string Raw(string path) => string.Join("\n", EmberTemplateRawTree.Capture(path).Nodes.Select(p => p.Key + ":" + p.Value));
        private void SaveFixtureScene(string path, string marker, bool additive)
        {
            var existing = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            // TestRunner可提供不列入SceneManagerSetup的空Untitled；仅接管已明确识别的空runner上下文。
            bool runnerBootstrap = !additive && _original.Length == 0 && existing.Length == 1
                && existing[0] == _runnerScene && string.IsNullOrEmpty(existing[0].path) && !existing[0].isDirty
                && _ownedHandles.Contains(EmberProjectLoadSceneLifecycle.Handle(existing[0]));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, runnerBootstrap ? NewSceneMode.Single : NewSceneMode.Additive);
            _ownedHandles.Add(EmberProjectLoadSceneLifecycle.Handle(scene));
            if (!additive)
                foreach (var old in existing.Where(s => s.IsValid())) { Assert.IsFalse(old.isDirty); Assert.IsTrue(EditorSceneManager.CloseScene(old, true)); }
            SceneManager.SetActiveScene(scene);
            var go = new GameObject(marker); SceneManager.MoveGameObjectToScene(go, scene);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
        }
        private void Source(string path, string marker = null)
        {
            string target = Path.Combine(_source, path.Substring(7)); Directory.CreateDirectory(Path.GetDirectoryName(target));
            string body = File.ReadAllText(path); if (marker != null) body = body.Replace("m_Name: OldMarker", "m_Name: " + marker);
            File.WriteAllText(target, body);
            File.WriteAllText(target + ".meta", Regex.Replace(File.ReadAllText(path + ".meta"), @"(?m)^guid: [a-f0-9]+", "guid: " + Guid.NewGuid().ToString("N")));
        }
        private EmberOperationResult Plan(out List<string> blockers, string policy = "restore_existing_paths", EmberOperationScene[] setup = null)
        {
            var request = new EmberOperationRequest { schemaVersion = 1, action = "load", targetIds = new[] { "fixture" }, projectRoot = _root,
                parameters = new EmberOperationParameters { scenePolicy = policy, sceneSetup = setup } };
            var result = new EmberOperationResult { projectRoot = _root, operationId = Guid.NewGuid().ToString("N"), action = "load", status = "fixture_only",
                targetIds = request.targetIds, loadedBusinessFingerprint = EmberProjectLoadSceneLifecycle.BusinessState(_root) };
            blockers = new List<string>(); EmberProjectLoadSceneLifecycle.PlanLoad(request, result, blockers, new List<EmberOperationDifference>());
            _operation = result; return result;
        }
        private void Park(EmberOperationResult result) { EmberProjectLoadSceneLifecycle.Park(result); Assert.AreEqual(1, SceneManager.sceneCount); }
        private void CommitFixture(EmberOperationResult result)
        {
            _fileCommits++;
            foreach (var scene in result.targetScenes)
            {
                string source = Path.Combine(_source, scene.path.Substring(7));
                File.Copy(source, scene.path, true); File.Copy(source + ".meta", scene.path + ".meta", true);
                AssetDatabase.ImportAsset(scene.path, ImportAssetOptions.ForceSynchronousImport);
            }
            result.filesCommitted = true;
            // 本夹具只改无脚本小场景资源；此字段是隔离scene后处理输入，不声称完成真实Load编译。
            result.compileStatus = "completed_observed"; result.sceneStatus = "awaiting_scene_restore";
            result.loadedBusinessFingerprint = EmberProjectLoadSceneLifecycle.BusinessState(_root);
            EmberProjectOperationJournal.Write(_root, result);
        }
        private List<string> RestoreBlockers(EmberOperationResult parent)
        {
            var blockers = new List<string>();
            EmberProjectLoadSceneLifecycle.PlanRestore(parent, new EmberOperationResult { projectRoot = _root }, blockers, new List<EmberOperationDifference>());
            return blockers;
        }
        private static string[] Markers() => Enumerable.Range(0, SceneManager.sceneCount).SelectMany(i => SceneManager.GetSceneAt(i).GetRootGameObjects()).Select(g => g.name).ToArray();

        [OneTimeSetUp] public void IdentifyRunnerBootstrap()
        {
            // 本版本TestRunner的CreateBootstrapSceneTask创建带Camera/Light的Untitled；必须以其真实job字段确认归属。
            var type = typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi).Assembly.GetType("UnityEditor.TestTools.TestRunner.TestRun.TestJobDataHolder");
            Assert.IsNotNull(type, "无法识别TestRunner上下文，保留现场");
            var holder = type.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy).GetValue(null);
            var runs = ((System.Collections.IEnumerable)type.GetField("TestRuns").GetValue(holder)).Cast<object>()
                .Where(r => (bool)r.GetType().GetField("isRunning").GetValue(r)).ToArray();
            Assert.AreEqual(1, runs.Length);
            _runnerScene = (Scene)runs[0].GetType().GetField("InitTestScene").GetValue(runs[0]);
            var current = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            // 前面的测试可已关闭 bootstrap 并恢复具名场景；不能要求同一 InitTestScene 活到整个程序集末尾。
            if (current.Length > 0 && current.All(s => s.IsValid() && !string.IsNullOrEmpty(s.path) && !s.isDirty)) return;
            Assert.IsTrue(current.Length == 1 && current[0] == _runnerScene && _runnerScene.IsValid()
                && string.IsNullOrEmpty(_runnerScene.path) && PrefabStageUtility.GetCurrentPrefabStage() == null,
                "保留无法确认归属的场景：runnerValid=" + _runnerScene.IsValid()
                + ", current=" + string.Join(";", current.Select(s => s.path + ":dirty=" + s.isDirty)));
            if (_runnerScene.isDirty)
            {
                // 全量前序测试可创建/销毁对象而留下dirty标记。只重建原生job明确持有且无残留的临时场景。
                var roots = _runnerScene.GetRootGameObjects();
                Assert.IsTrue(roots.Length == 0 || roots.Length == 2
                    && roots.Count(g => g.name == "Main Camera" && g.GetComponent<Camera>() != null) == 1
                    && roots.Count(g => g.name == "Directional Light" && g.GetComponent<Light>() != null) == 1,
                    "runner临时场景存在未知根对象，保留现场");
                var allowed = new HashSet<string> { "UnityEngine.Transform", "UnityEngine.Camera", "UnityEngine.AudioListener",
                    "UnityEngine.Light", "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData",
                    "UnityEngine.Rendering.Universal.UniversalAdditionalLightData" };
                Assert.IsTrue(roots.All(g => g.transform.childCount == 0
                    && g.GetComponents<Component>().All(c => c != null && allowed.Contains(c.GetType().FullName))),
                    "runner临时场景存在未知组件或子对象，保留现场");
                TestContext.Out.WriteLine("重建已确认归属的TestRunner bootstrap：" + string.Join(",", roots.Select(g => g.name)));
                _runnerScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Assert.IsFalse(_runnerScene.isDirty);
            }
        }

        [SetUp] public void SetUp()
        {
            _original = null; _folder = null; _library = null; _operation = null;
            _originalFiles.Clear(); _ownedHandles.Clear();
            Assert.IsEmpty(EmberProjectOperationGate.Owner, "保留真实项目的未完成操作");
            Assert.IsNull(PrefabStageUtility.GetCurrentPrefabStage(), "保留用户PrefabStage，先完成明确前置步骤再测试");
            Assert.IsFalse(EmberProjectDirtyAssets.BlockingForSceneOnly(), "保留用户作者dirty内容，不自动保存或清dirty");
            _root = Path.GetFullPath(Directory.GetParent(Application.dataPath).FullName);
            _original = EditorSceneManager.GetSceneManagerSetup(); Assert.IsTrue(_original.All(s => !string.IsNullOrEmpty(s.path)), "保留用户Untitled");
            if (_original.Length == 0)
            {
                Assert.AreEqual(1, SceneManager.sceneCount, "只接受TestRunner的唯一空上下文");
                var runner = SceneManager.GetSceneAt(0);
                Assert.IsTrue(runner == _runnerScene && string.IsNullOrEmpty(runner.path) && !runner.isDirty, "保留非runner或dirty Untitled");
                _ownedHandles.Add(EmberProjectLoadSceneLifecycle.Handle(runner));
            }
            foreach (var setup in _original) { _originalFiles[setup.path] = Raw(setup.path); _originalFiles[setup.path + ".meta"] = Raw(setup.path + ".meta"); }
            string id = Guid.NewGuid().ToString("N"); _folder = "Assets/EmberLS-" + id; AssetDatabase.CreateFolder("Assets", "EmberLS-" + id);
            _library = Path.GetFullPath(Path.Combine("Library", "ELS-" + id)); _source = Path.Combine(_library, "Source");
            _a = _folder + "/A.unity"; _b = _folder + "/B.unity";
            SaveFixtureScene(_a, "OldMarker", false); Source(_a, "NewMarker");
            EmberProjectLoadSceneLifecycle.TestManagedPrefix = _folder + "/"; EmberProjectLoadSceneLifecycle.TestTemplateAssets = _source;
            _fileCommits = 0;
        }
        [TearDown] public void TearDown()
        {
            EmberProjectLoadSceneLifecycle.BeforeCloseForTest = null; EmberProjectLoadSceneLifecycle.BeforeRestoreForTest = null;
            EmberProjectLoadSceneLifecycle.TestManagedPrefix = null; EmberProjectLoadSceneLifecycle.TestTemplateAssets = null;
            if (_original == null || _folder == null) return;
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                Assert.IsTrue(stage.assetPath.StartsWith(_folder + "/", StringComparison.Ordinal));
                if (stage.scene.isDirty)
                {
                    var save = stage.GetType().GetMethod("SavePrefab", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                        null, Type.EmptyTypes, null) ?? throw new InvalidOperationException("无法保存本次自有PrefabStage夹具，保留现场");
                    Assert.AreEqual(true, save.Invoke(stage, null), "自有Prefab夹具保存失败，保留Stage");
                }
                StageUtility.GoToMainStage();
            }
            // 仅此夹具持有的scene可丢弃；出现未知用户scene则保留现场并失败。
            foreach (int i in Enumerable.Range(0, SceneManager.sceneCount))
            {
                var scene = SceneManager.GetSceneAt(i);
                Assert.IsTrue(scene.path.StartsWith(_folder + "/", StringComparison.Ordinal)
                    || string.IsNullOrEmpty(scene.path) && (_ownedHandles.Contains(EmberProjectLoadSceneLifecycle.Handle(scene))
                        || _operation?.parkingHandle == EmberProjectLoadSceneLifecycle.Handle(scene)), "未知scene，停止夹具清理");
            }
            foreach (var item in _originalFiles) Assert.AreEqual(item.Value, Raw(item.Key), "用户原scene字节变化");
            // 清理的是本case明确创建的scene；不保存或discard任何原用户scene。
            _runnerScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (_original.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(_original);
            if (_operation != null) { _operation.sceneStatus = "completed"; _operation.status = "test_fixture_complete"; EmberProjectOperationJournal.Write(_root, _operation); EmberProjectOperationGate.Release(_operation.operationId); }
            Assert.IsTrue(Path.GetFullPath(_folder).StartsWith(Path.Combine(_root, "Assets") + Path.DirectorySeparatorChar));
            Assert.IsTrue(AssetDatabase.DeleteAsset(_folder));
            if (Directory.Exists(_library)) { Assert.IsTrue(_library.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar)); Directory.Delete(_library, true); }
        }
        [Test] public void LS01_PreviewCapturesOrderedLoadedAndUnloadedScenesWithoutMutation()
        {
            SaveFixtureScene(_b, "Second", true); Source(_b);
            EditorSceneManager.CloseScene(SceneManager.GetSceneByPath(_b), false);
            string before = EmberProjectLoadSceneLifecycle.Context(_root); var plan = Plan(out var blockers);
            CollectionAssert.IsEmpty(blockers); Assert.AreEqual(2, plan.scenePlan.Length); Assert.IsFalse(plan.scenePlan[1].loaded);
            Assert.AreEqual(before, EmberProjectLoadSceneLifecycle.Context(_root)); Assert.AreEqual(0, _fileCommits);
        }
        [Test] public void LS02_SamePathChangedGuidAndBytes_ParksThenOpensNewMarker()
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); string originalGuid = AssetDatabase.AssetPathToGUID(_a);
            Park(plan); Assert.IsFalse(Markers().Contains("OldMarker")); CommitFixture(plan);
            CollectionAssert.IsEmpty(RestoreBlockers(plan)); EmberProjectLoadSceneLifecycle.Restore(plan);
            Assert.Contains("NewMarker", Markers()); Assert.AreNotEqual(originalGuid, AssetDatabase.AssetPathToGUID(_a)); Assert.AreEqual(1, _fileCommits);
        }
        [Test] public void LS03_MissingActivePathRequiresExplicitTargetBeforeParking()
        {
            SaveFixtureScene(_b, "Second", true); Source(_b); EditorSceneManager.CloseScene(SceneManager.GetSceneByPath(_b), true);
            File.Delete(Path.Combine(_source, _a.Substring(7))); string before = EmberProjectLoadSceneLifecycle.Context(_root);
            Plan(out var blocked); Assert.IsTrue(blocked.Any(b => b.StartsWith("scene_target_required"))); Assert.AreEqual(before, EmberProjectLoadSceneLifecycle.Context(_root));
            var plan = Plan(out var allowed, "open_target_setup", new[] { new EmberOperationScene { path = _b, loaded = true, active = true } });
            CollectionAssert.IsEmpty(allowed); Park(plan); CommitFixture(plan); CollectionAssert.IsEmpty(RestoreBlockers(plan));
            EmberProjectLoadSceneLifecycle.Restore(plan); Assert.AreEqual(_b, SceneManager.GetActiveScene().path);
        }
        [TestCase("dirty")][TestCase("untitled")][TestCase("prefab")][TestCase("dirtyPrefab")]
        public void LS04_ProtectsDirtyUntitledAndEveryPrefabStage(string kind)
        {
            if (kind == "dirty") { new GameObject("owned-dirty"); EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
            if (kind == "untitled") _ownedHandles.Add(EmberProjectLoadSceneLifecycle.Handle(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive)));
            if (kind.Contains("refab"))
            {
                var go = new GameObject("OwnedPrefab"); PrefabUtility.SaveAsPrefabAsset(go, _folder + "/Owned.prefab"); UnityEngine.Object.DestroyImmediate(go);
                Assert.AreEqual(_a, SceneManager.GetActiveScene().path); Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), _a));
                var stage = PrefabStageUtility.OpenPrefab(_folder + "/Owned.prefab");
                if (kind == "dirtyPrefab") { stage.prefabContentsRoot.transform.localPosition = Vector3.one; EditorSceneManager.MarkSceneDirty(stage.scene); }
            }
            string before = EmberProjectLoadSceneLifecycle.Context(_root); string bytes = Raw(_a);
            Plan(out var blockers); Assert.IsNotEmpty(blockers); Assert.AreEqual(before, EmberProjectLoadSceneLifecycle.Context(_root)); Assert.AreEqual(bytes, Raw(_a)); Assert.AreEqual(0, _fileCommits);
        }
        [TestCase("active")][TestCase("meta")][TestCase("loaded")]
        public void LS05_OnlySceneContextChangesInvalidateIntent(string kind)
        {
            SaveFixtureScene(_b, "Second", true); Source(_b); var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers);
            string before = EmberProjectLoadSceneLifecycle.Context(_root); string originalMeta = File.ReadAllText(_a + ".meta");
            try
            {
                if (kind == "active") SceneManager.SetActiveScene(SceneManager.GetSceneByPath(_a));
                else if (kind == "loaded") EditorSceneManager.CloseScene(SceneManager.GetSceneByPath(_b), false);
                else File.AppendAllText(_a + ".meta", "\nuserData: drift\n");
                Assert.AreNotEqual(before, EmberProjectLoadSceneLifecycle.Context(_root)); Assert.Throws<InvalidOperationException>(() => Park(plan)); Assert.AreEqual(0, _fileCommits);
            }
            finally { File.WriteAllText(_a + ".meta", originalMeta); }
        }
        [TestCase(0)][TestCase(1)] public void LS06_CloseFaultNeverStartsFileLoad(int boundary)
        {
            SaveFixtureScene(_b, "Second", true); Source(_b); var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers);
            EmberProjectLoadSceneLifecycle.BeforeCloseForTest = i => { if (i == boundary) throw new IOException("close fault"); };
            Assert.Throws<IOException>(() => Park(plan)); Assert.AreEqual(boundary, plan.closedScenes.Length); Assert.AreEqual(0, _fileCommits);
        }
        [TestCase(false)][TestCase(true)] public void LS07_RollbackCanRestoreButRecoveryCannot(bool recovery)
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); Park(plan);
            plan.targetScenes = plan.scenePlan; plan.status = recovery ? "recovery_required" : "failed_rolled_back";
            if (recovery) plan.sceneStatus = "blocked_by_file_recovery";
            var restore = RestoreBlockers(plan);
            if (recovery) { Assert.IsNotEmpty(restore); Assert.AreEqual(1, SceneManager.sceneCount); }
            else { CollectionAssert.IsEmpty(restore); EmberProjectLoadSceneLifecycle.Restore(plan); Assert.Contains("OldMarker", Markers()); }
            Assert.AreEqual(0, _fileCommits);
        }
        [Test] public void LS08_OpenFailureRetriesOnlySceneStep()
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); Park(plan); CommitFixture(plan);
            EmberProjectLoadSceneLifecycle.BeforeRestoreForTest = () => throw new IOException("open fault");
            Assert.Throws<IOException>(() => EmberProjectLoadSceneLifecycle.Restore(plan)); Assert.AreEqual("restore_failed", plan.sceneStatus);
            EmberProjectLoadSceneLifecycle.BeforeRestoreForTest = null; CollectionAssert.IsEmpty(RestoreBlockers(plan)); EmberProjectLoadSceneLifecycle.Restore(plan);
            Assert.Contains("NewMarker", Markers()); Assert.AreEqual(1, _fileCommits);
        }
        [Test] public void LS09_UnknownParkingOwnerRejectsWithoutClaimingUntitled()
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); Park(plan); CommitFixture(plan);
            SessionState.SetString("Ember.LoadScenes.Owner." + plan.operationId, "unknown"); Assert.IsNotEmpty(RestoreBlockers(plan)); Assert.AreEqual(1, SceneManager.sceneCount);
        }
        [Test] public void LS10_UserNewSceneBlocksRestoreWithoutClosingIt()
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); Park(plan); CommitFixture(plan);
            _ownedHandles.Add(EmberProjectLoadSceneLifecycle.Handle(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single)));
            string before = EmberProjectLoadSceneLifecycle.Context(_root);
            Assert.IsNotEmpty(RestoreBlockers(plan)); Assert.AreEqual(before, EmberProjectLoadSceneLifecycle.Context(_root));
        }
        [Test] public void LS11_OpenCallbackDirtyIsReportedAndNeverSaved()
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); Park(plan); CommitFixture(plan); string raw = Raw(_a);
            void Opened(Scene scene, OpenSceneMode mode) { if (scene.path == _a) { var go = new GameObject("callback-owned"); SceneManager.MoveGameObjectToScene(go, scene); EditorSceneManager.MarkSceneDirty(scene); } }
            EditorSceneManager.sceneOpened += Opened;
            try { EmberProjectLoadSceneLifecycle.Restore(plan); Assert.Contains(_a, plan.dirtyAfterOpen); Assert.AreEqual(raw, Raw(_a)); }
            finally { EditorSceneManager.sceneOpened -= Opened; }
        }

        [Test] public void LS12_ExplicitExistingTargetsConfirmationDoesNotWriteScenes()
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); Park(plan); CommitFixture(plan);
            EditorSceneManager.OpenScene(_a, OpenSceneMode.Single);
            var preview = new EmberOperationResult { projectRoot = _root };
            EmberProjectLoadSceneLifecycle.PlanRestore(plan, preview, blockers, new List<EmberOperationDifference>(), "confirm_existing_targets");
            CollectionAssert.IsEmpty(blockers);
            string before = EmberProjectLoadSceneLifecycle.Context(_root); string bytes = Raw(_a);
            int opened = 0, closed = 0, saved = 0;
            void Opened(Scene scene, OpenSceneMode mode) => opened++;
            void Closed(Scene scene) => closed++;
            void Saved(Scene scene) => saved++;
            EditorSceneManager.sceneOpened += Opened; EditorSceneManager.sceneClosed += Closed; EditorSceneManager.sceneSaved += Saved;
            try { EmberProjectLoadSceneLifecycle.ConfirmExistingTargets(plan); }
            finally { EditorSceneManager.sceneOpened -= Opened; EditorSceneManager.sceneClosed -= Closed; EditorSceneManager.sceneSaved -= Saved; }
            Assert.AreEqual(before, EmberProjectLoadSceneLifecycle.Context(_root)); Assert.AreEqual(bytes, Raw(_a));
            Assert.AreEqual(0, opened + closed + saved); Assert.AreEqual("completed", plan.sceneStatus);
            Assert.IsTrue(plan.events.Any(e => e.phase == "scene_targets_confirmed_existing"));
        }

        [TestCase("extra")][TestCase("dirty")][TestCase("session")][TestCase("guid")][TestCase("business")]
        public void LS13_ExistingTargetsConfirmationRejectsChangedContext(string kind)
        {
            var plan = Plan(out var blockers); CollectionAssert.IsEmpty(blockers); Park(plan); CommitFixture(plan);
            EditorSceneManager.OpenScene(_a, OpenSceneMode.Single);
            if (kind == "extra") _ownedHandles.Add(EmberProjectLoadSceneLifecycle.Handle(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive)));
            if (kind == "dirty") EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            if (kind == "session") plan.sceneSession = "other-session";
            if (kind == "guid") plan.targetScenes[0].guid = Guid.NewGuid().ToString("N");
            if (kind == "business") plan.loadedBusinessFingerprint = "changed";
            string before = EmberProjectLoadSceneLifecycle.Context(_root);
            EmberProjectLoadSceneLifecycle.PlanRestore(plan, new EmberOperationResult { projectRoot = _root }, blockers, new List<EmberOperationDifference>(), "confirm_existing_targets");
            Assert.IsNotEmpty(blockers); Assert.AreEqual(before, EmberProjectLoadSceneLifecycle.Context(_root));
            Assert.Throws<InvalidOperationException>(() => EmberProjectLoadSceneLifecycle.ConfirmExistingTargets(plan));
            Assert.AreEqual("awaiting_scene_restore", plan.sceneStatus);
        }
    }
}
