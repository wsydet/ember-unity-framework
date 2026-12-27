using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Ember.Core;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    public sealed class EmberLevelSceneTests
    {
        #region 内部参数
        private string _folder;
        private Scene _fixture;
        private bool _runner;
        private EmberSceneModeConfig _config;
        private EmberSceneProof _proof;
        private string _a, _b, _host;
        private const BindingFlags INSTANCE = BindingFlags.NonPublic | BindingFlags.Instance;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private EmberSceneModeService.Result Freeze(EmberSceneMode mode)
        {
            Assert.IsTrue(_config, "临时配置已释放");
            _config.Mode = _proof.Mode = mode;
            var paths = (mode == EmberSceneMode.Example ? new[] { 0, 1, 2, 7, 8, 9, 10 } : new[] { 0, 4, 5, 6, 7, 9, 10 })
                .Select(i => _proof.Entries[i].Path).ToArray();
            var player = JsonUtility.FromJson<EmberPlayerSceneProof>(EmberPlayerSceneProof.Encode(null, _proof, paths));
            _proof.Entries = player.rows.Select(x => (x.key, x.guid, x.path)).ToArray();
            _proof.BuildPaths = player.paths;
            Assert.IsTrue(EmberSceneModeSnapshot.TryFreeze(_config, _proof, paths[0], paths, out var snapshot, out var why), why);
            return new EmberSceneModeService.Result { State = SceneModeState.Ready, Proof = _proof,
                Required = paths, Snapshot = snapshot, Signature = snapshot.Fingerprint };
        }

        private sealed class Game : GameplayState
        {
            internal object Received;
            protected override void OnGameplayEnter(object args) => Received = args;
        }

        private static Scene Route(EmberModeSession session, EmberLevelSceneBindings.Entry entry, Func<string, Scene> open)
        {
            var machine = new EmberStateMachine();
            var game = new Game();
            machine.Register(new InitState());
            machine.Register(new MainState());
            machine.Register(game);
            machine.Register(new SettingsState());
            typeof(EmberStateMachine).GetMethod("BindMode", INSTANCE).Invoke(machine, new object[] { session });
            typeof(EmberStateMachine).GetField("_current", INSTANCE).SetValue(machine, machine.GetState<MainState>());
            var request = new { level = entry.LevelId, checkpoint = "gate" };
            string target = null;
            Scene loaded = default;
            EmberTransitionStatus busy = default;
            machine.OnSceneTransitionAsync = async context =>
            {
                target = context.ToScene;
                busy = entry.RequestGameplay(machine, request).Completion.Result.Status;
                loaded = open(entry.Host.Path);
                await context.PrepareAsync();
                context.Proceed();
            };
            var operation = entry.RequestGameplay(machine, request);
            Assert.IsTrue(operation.Completion.IsCompleted);
            Assert.AreEqual(EmberTransitionStatus.Completed, operation.Completion.Result.Status, operation.Completion.Result.Error);
            Assert.AreEqual(EmberTransitionStatus.Busy, busy);
            Assert.AreEqual("Both", target);
            Assert.AreSame(request, game.Received);
            TestContext.WriteLine($"{request.level}/{request.checkpoint} -> {target}");
            game.OnExit();
            return loaded;
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        [OneTimeSetUp]
        public void Setup()
        {
            if (!EmberProjectSetup.IsEmbeddedPackage()) Assert.Ignore("场景夹具仅在可写的维护工程运行。");
            const string root = "Packages/com.ember/Tests/EditMode";
            var name = "LevelScenes-" + Guid.NewGuid().ToString("N");
            _folder = root + "/" + name;
            AssetDatabase.CreateFolder(root, name);
            AssetDatabase.CreateFolder(_folder, "A");
            AssetDatabase.CreateFolder(_folder, "B");
            _config = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            _config.hideFlags = HideFlags.HideAndDontSave;
            _proof = FrameworkSceneBootstrapperEditTests.Proof(_config, "Lobby");
            _config.Extras[2] = new EmberSceneExtra { Id = "a", Scope = EmberSceneScope.Shared, Usage = EmberExtraUsage.Auxiliary, Scene = "Content" };
            _config.Extras = _config.Extras.Append(new EmberSceneExtra { Id = "b", Scope = EmberSceneScope.Shared,
                Usage = EmberExtraUsage.Auxiliary, Scene = "Content" }).ToArray();
            _a = _folder + "/A/Content.unity";
            _b = _folder + "/B/Content.unity";
            _host = _folder + "/Both.unity";
            _proof.Entries[9] = ("Shared.Auxiliary.a", "", _a);
            _proof.Entries = _proof.Entries.Append(("Shared.Auxiliary.b", "", _b)).ToArray();
            var current = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(current.path))
            {
                // 仅接管本版本 TestRunner 实际持有的干净临时场景，不处理用户 Untitled。
                var type = typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi).Assembly
                    .GetType("UnityEditor.TestTools.TestRunner.TestRun.TestJobDataHolder");
                var holder = type.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
                var run = ((System.Collections.IEnumerable)type.GetField("TestRuns").GetValue(holder)).Cast<object>()
                    .Single(r => (bool)r.GetType().GetField("isRunning").GetValue(r));
                Assert.AreEqual(current, (Scene)run.GetType().GetField("InitTestScene").GetValue(run));
                Assert.IsTrue(!current.isDirty && SceneManager.sceneCount == 1 && PrefabStageUtility.GetCurrentPrefabStage() == null);
                _runner = true;
            }
            _fixture = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, _runner ? NewSceneMode.Single : NewSceneMode.Additive);
            var scene = _fixture;
            try
            {
                for (int i = 0; i < _proof.Entries.Length; i++)
                {
                    var row = _proof.Entries[i];
                    var path = row.Path.Replace("Assets/", _folder + "/");
                    Assert.IsTrue(EditorSceneManager.SaveScene(scene, path, i != 0));
                    _proof.Entries[i] = (row.Key, AssetDatabase.AssetPathToGUID(path), path);
                }
            }
            catch { Cleanup(); throw; }
        }

        [OneTimeTearDown]
        public void Cleanup()
        {
            if (_fixture.IsValid())
            {
                if (_runner)
                {
                    Assert.IsTrue(SceneManager.sceneCount == 1 && !_fixture.isDirty);
                    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                }
                else EditorSceneManager.CloseScene(_fixture, true);
            }
            if (_config) Object.DestroyImmediate(_config);
            if (_folder != null && AssetDatabase.IsValidFolder(_folder)) AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void BothModesRequireExactProofAndUniqueOwners()
        {
            foreach (var mode in new[] { EmberSceneMode.Example, EmberSceneMode.Production })
            {
                var result = Freeze(mode);
                var paths = result.Required;
                var snapshot = result.Snapshot;
                Assert.IsFalse(snapshot.TryGetExtra("a", EmberExtraUsage.Auxiliary, out _));
                Assert.IsFalse(snapshot.TryResolveExtraIdentity("b", EmberExtraUsage.Gameplay, out _));
                Assert.AreEqual(mode == EmberSceneMode.Example, snapshot.TryResolveExtraIdentity("demo", EmberExtraUsage.Gameplay, out _));
                var rows = paths.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
                var owner = new EmberBuildSceneDeclarations.Entry { owner = "test", lastPath = _a,
                    guid = AssetDatabase.AssetPathToGUID(_a), enabled = true };
                var second = new EmberBuildSceneDeclarations.Entry { owner = "test", lastPath = _b,
                    guid = AssetDatabase.AssetPathToGUID(_b), enabled = true };
                var plan = EmberSceneModeService.Plan(result, rows, new[] { owner, second });
                CollectionAssert.AreEqual(paths, plan.Select(x => x.path));
                Assert.Throws<InvalidOperationException>(() => EmberSceneModeService.Plan(result, rows, new[] { owner, owner }));
                EmberBuildSceneRegistry.CheckList(paths[0], paths, true, result);
                Assert.Throws<InvalidOperationException>(() => EmberBuildSceneRegistry.CheckList(paths[0], paths, true));
                result.Preview = true;
                Assert.Throws<InvalidOperationException>(() => EmberBuildSceneRegistry.CheckList(paths[0], paths, true, result));
                result.Preview = false;
                var hostGuid = _proof.Entries[7].Guid;
                string Check(string id, string path, string guid) =>
                    EmberSceneModeService.CheckTrialScenes(result, "both", _host, hostGuid, new[] { (id, path, guid) });
                Assert.IsNotEmpty(Check("a", _a, owner.guid));
                Assert.Throws<InvalidOperationException>(() => Check(null, _a, owner.guid));
                Assert.Throws<InvalidOperationException>(() => Check("a", _b, second.guid));
                Assert.Throws<InvalidOperationException>(() => Check("b", _b, owner.guid));
                Assert.Throws<InvalidOperationException>(() => Check("missing", _b, second.guid));
            }
            var frozen = Freeze(EmberSceneMode.Production).Snapshot;
            bool Invalid() => !EmberSceneModeSnapshot.TryFreeze(_config, _proof, _proof.Entries[0].Path,
                _proof.BuildPaths, out _, out _);
            (_proof.BuildPaths[0], _proof.BuildPaths[1]) = (_proof.BuildPaths[1], _proof.BuildPaths[0]);
            Assert.IsTrue(Invalid());
            (_proof.BuildPaths[0], _proof.BuildPaths[1]) = (_proof.BuildPaths[1], _proof.BuildPaths[0]);
            _config.Extras[3].Scene = "Stale";
            Assert.IsTrue(Invalid());
            _config.Extras[3].Scene = "Content";
            _proof.BuildPaths = _proof.BuildPaths.Append(_folder + "/Unknown.unity").ToArray();
            Assert.IsTrue(Invalid());
            _proof.BuildPaths = _proof.BuildPaths.SkipLast(1).ToArray();
            var last = _proof.Entries[10];
            _proof.Entries[10].Guid = _proof.Entries[9].Guid;
            Assert.IsTrue(Invalid());
            _proof.Entries[10] = last;
            _proof.Entries[10].Path = _a;
            Assert.IsTrue(Invalid());
            _proof.Entries[10] = last;
            _config.Extras[3].Usage = EmberExtraUsage.Gameplay;
            _proof.Entries[10].Key = "Shared.Gameplay.b";
            Assert.IsTrue(Invalid());
            Assert.IsTrue(frozen.TryResolveExtraIdentity("b", EmberExtraUsage.Auxiliary, out var identity));
            Assert.IsTrue(identity.Matches(_b, last.Guid));
            _config.Extras[3].Usage = EmberExtraUsage.Auxiliary;
            _proof.Entries[10] = last;
        }

        [Test]
        public void SharedHostRoutesAndLoadsExactAdditiveInstances()
        {
            var snapshot = Freeze(EmberSceneMode.Production).Snapshot;
            Assert.AreEqual(1, _proof.BuildPaths.Count(p => p == _host));
            var guid = _proof.Entries[7].Guid;
            var rows = new[] {
                new EmberLevelSceneBinding { LevelId = "one", HostId = "both", HostPath = _host, AuxiliaryIds = new[] { "a", "b" } },
                new EmberLevelSceneBinding { LevelId = "two", HostId = "both", HostGuid = guid, AuxiliaryIds = new[] { "b" } }
            };
            var current = typeof(EmberSceneModeBootstrap).GetProperty("Current", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNull(current.GetValue(null));
            EmberModeSession Create() => (EmberModeSession)Activator.CreateInstance(typeof(EmberModeSession), INSTANCE, null,
                new object[] { snapshot, CancellationToken.None, rows }, null);
            rows[1].LevelId = "ONE";
            Assert.IsInstanceOf<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => Create()).InnerException);
            rows[1].LevelId = "two";
            rows[1].AuxiliaryIds = new[] { "a", "a" };
            Assert.IsInstanceOf<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => Create()).InnerException);
            rows[1].AuxiliaryIds = new[] { "demo" };
            Assert.IsInstanceOf<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => Create()).InnerException);
            rows[1].AuxiliaryIds = new[] { "b" };
            var session = Create();
            rows[0].AuxiliaryIds[0] = "other";
            var levels = session.Levels;
            var scenes = new List<Scene>();
            var held = new List<EmberLevelSceneBindings.Reservation>();
            bool hadCollector = EmberModuleCollector.IsValid;
            var collector = EmberModuleCollector.Instance;
            // 生产模式夹具不允许扫描在场模板的业务模块。绑定失败时保留原有收集器。
            typeof(EmberModuleCollector).GetMethod("BindModules", INSTANCE)
                .Invoke(collector, new object[] { Array.Empty<Type>() });
            Scene Open(string path)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                scenes.Add(scene);
                Assert.AreEqual(path, scene.path);
                TestContext.WriteLine($"{path} {AssetDatabase.AssetPathToGUID(path)} handle={scene.handle}");
                return scene;
            }
            try
            {
                current.SetValue(null, session);
                Assert.IsFalse(levels.TryBegin("unknown", _host, guid, default, out _));
                Assert.IsFalse(levels.TryBegin("one", "Assets/Fake/Both.unity", guid, default, out _));
                Assert.IsTrue(levels.TryBegin("one", _host, guid, default, out var first));
                Assert.IsFalse(levels.TryBegin("two", _host, guid, default, out _));
                var host = Route(session, first, Open);
                Assert.IsFalse(first.TryReserve("a", _b, null, out _));
                Assert.IsTrue(first.TryReserve("a", _a, null, out var a));
                held.Add(a);
                Assert.IsFalse(first.TryReserve("a", _a, null, out _));
                Assert.IsTrue(first.TryReserve("b", null, _proof.Entries[10].Guid, out var b));
                held.Add(b);
                var left = Open(a.Identity.Path);
                var right = Open(b.Identity.Path);
                Assert.AreNotEqual(left.handle, right.handle);
                Assert.IsFalse(a.TryAccept(right));
                Assert.IsTrue(a.TryAccept(left));
                Assert.IsTrue(b.TryAccept(right));
                Assert.IsFalse(a.ReleaseAfterCleanup());
                Assert.IsTrue(EditorSceneManager.CloseScene(left, true));
                Assert.IsTrue(right.isLoaded);
                Assert.IsTrue(a.ReleaseAfterCleanup());
                Assert.IsTrue(EditorSceneManager.CloseScene(right, true));
                Assert.IsTrue(b.ReleaseAfterCleanup());
                Assert.IsTrue(EditorSceneManager.CloseScene(host, true));
                first.Dispose();
                using var token = new CancellationTokenSource();
                Assert.IsTrue(levels.TryBegin("two", null, guid, token.Token, out var second));
                Route(session, second, Open);
                Assert.IsFalse(second.TryReserve("a", _a, null, out _));
                Assert.IsTrue(second.TryReserve("b", _b, null, out var late));
                held.Add(late);
                token.Cancel();
                var cancelled = Open(late.Identity.Path);
                Assert.IsFalse(late.TryAccept(cancelled));
                Assert.IsTrue(cancelled.isLoaded);
                Assert.IsTrue(EditorSceneManager.CloseScene(cancelled, true));
                Assert.IsTrue(late.ReleaseAfterCleanup());
                second.Dispose();
                current.SetValue(null, null);
                Assert.IsFalse(levels.TryBegin("one", _host, guid, default, out _));
            }
            finally
            {
                current.SetValue(null, null);
                collector.DestroyAll();
                if (!hadCollector) EmberModuleCollector.Destroy();
                foreach (var scene in scenes.Where(s => s.IsValid())) EditorSceneManager.CloseScene(scene, true);
                foreach (var reservation in held) reservation.ReleaseAfterCleanup();
            }
        }

        [Test]
        public void QuickOpenerSelectsBothPathsAndRejectsDrift()
        {
            var result = Freeze(EmberSceneMode.Example);
            var window = ScriptableObject.CreateInstance<EmberSceneQuickOpener>();
            var type = window.GetType();
            void Set(string field, object value) => type.GetField(field, INSTANCE).SetValue(window, value);
            object Invoke(string name, params object[] args) => type.GetMethod(name, INSTANCE).Invoke(window, args);
            var before = SceneManager.GetActiveScene();
            var context = EmberSceneModeService.Context();
            try
            {
                Set("_result", result);
                Set("_pin", EmberSceneMode.Production);
                Invoke("UpdateMapping", new object[] { null });
                Set("_mainIndex", 0);
                var toggles = (List<bool>)type.GetField("_overlayToggles", INSTANCE).GetValue(window);
                toggles[1] = toggles[2] = true;
                var paths = (string[])Invoke("Targets");
                CollectionAssert.Contains(paths, _a);
                CollectionAssert.Contains(paths, _b);
                foreach (bool drift in new[] { false, true })
                {
                    int reads = 0;
                    Invoke("OpenChecked", (Func<bool>)(() => drift), (Action)(() =>
                    {
                        if (++reads == 2) toggles[1] = false;
                    }));
                    Assert.AreEqual(drift ? 2 : 1, reads);
                    Assert.AreEqual(before, SceneManager.GetActiveScene());
                    Assert.AreEqual(context, EmberSceneModeService.Context());
                    Assert.AreEqual(EmberSceneMode.Example, _proof.Mode);
                }
            }
            finally { Object.DestroyImmediate(window); }
        }
        #endregion
    }
}
