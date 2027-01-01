using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Ember.Core;
using Ember.UI;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Ember.Scene.Tests
{
    /// <summary>真实 EUI 页面生命周期与请求 Runner 集成，场景端口由受控测试替身提供。</summary>
    public sealed class BootstrapFlowTests
    {
        [ExplicitBootstrap]
        private sealed class Lobby : MainState
        {
            public int Count;
            public string Path = "ProjectLobby";
            public int Entries, Backgrounds;
            public UniTaskCompletionSource Background;
            public override string ScenePath => Path;
            protected override void OnMainEnter(object args) => Entries++;
#if UNITY_EDITOR
            // Editor 诊断测试可见 Core 的 internal 成员，保持基类的可见性。
            protected internal override UniTask LoadBackgroundAsync()
#else
            protected override UniTask LoadBackgroundAsync()
#endif
            {
                Backgrounds++;
                return Background?.Task ?? UniTask.CompletedTask;
            }
            protected override void OnOpeningAnimationEnd() => Count++;
        }

        [ExplicitBootstrap]
        private sealed class ProbeInit : InitState
        {
            public int Entries, Ticks;
            public override void OnEnter(object args)
            {
                Entries++;
                typeof(EmberLifetime).GetMethod("MarkReady", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(GameLauncher.CurrentLifetime, null);
            }
            public override void OnUpdate() => Ticks++;
            public UniTask Load(EmberStateMachine machine) => (UniTask)typeof(InitState)
                .GetMethod("LoadMainSceneAsync", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(this, new object[] { machine });
        }

        private sealed class ModeProof : IEmberSceneProofSource
        {
            public EmberSceneProof Value;
            public EmberSceneProof Verify(GameLauncher launcher, EmberSceneModeConfig config) => Value;
        }

        private static EmberSceneProof Proof(EmberSceneModeConfig config, string lobby)
        {
            string Id() => System.Guid.NewGuid().ToString("N");
            config.ProjectId = "fixture";
            config.Example = new EmberSceneGroup { Main = lobby, Gameplay = "Game", Settings = "Popup",
                Presentation = EmberSettingsPresentation.Popup };
            config.Production = new EmberSceneGroup { Main = "Prod", Gameplay = "World", Settings = "Overlay",
                Presentation = EmberSettingsPresentation.Additive };
            config.Extras = new[]
            {
                new EmberSceneExtra { Id = "both", Usage = EmberExtraUsage.Gameplay, Scope = EmberSceneScope.Shared, Scene = "Both" },
                new EmberSceneExtra { Id = "demo", Usage = EmberExtraUsage.Gameplay, Scene = "Demo" },
                new EmberSceneExtra { Id = "aux", Usage = EmberExtraUsage.Auxiliary, Scene = "Aux" }
            };
            return new EmberSceneProof
            {
                Schema = 1, Config = config, ConfigGuid = Id(), Token = Id(), ProjectId = config.ProjectId,
                Fingerprint = "fixture", Mode = config.Mode, Example = config.Example.Presentation,
                Production = config.Production.Presentation,
                Entries = new[]
                {
                    ("Startup", Id(), "Assets/Boot.unity"),
                    ("Example.Main", Id(), "Assets/" + lobby + ".unity"),
                    ("Example.Gameplay", Id(), "Assets/Game.unity"),
                    ("Example.Settings", Id(), "Assets/Popup.unity"),
                    ("Production.Main", Id(), "Assets/Prod.unity"),
                    ("Production.Gameplay", Id(), "Assets/World.unity"),
                    ("Production.Settings", Id(), "Assets/Overlay.unity"),
                    ("Shared.Gameplay.both", Id(), "Assets/Both.unity"),
                    ("Example.Gameplay.demo", Id(), "Assets/Demo.unity"),
                    ("Example.Auxiliary.aux", Id(), "Assets/Aux.unity")
                }
            };
        }

        [ExplicitBootstrap]
        private sealed class ModeGame : GameplayState, IEmberInPlaceState
        {
            public bool Fail, FailCommit;
            public int Ticks, Aborts;
            public Action<SceneTransitionContext> DuringPrepare, DuringAbort;
            public override UniTask PrepareEnterAsync(SceneTransitionContext request)
            {
                DuringPrepare?.Invoke(request);
                if (Fail) throw new InvalidOperationException("prepare");
                return UniTask.CompletedTask;
            }
            public override UniTask AbortPrepareAsync(SceneTransitionContext request)
            {
                Aborts++;
                DuringAbort?.Invoke(request);
                return UniTask.CompletedTask;
            }
            protected override void OnGameplayEnter(object args)
            {
                if (FailCommit) throw new InvalidOperationException("commit failure");
            }
            protected override void OnGameplayUpdate() => Ticks++;
            public override string ScenePath => throw new InvalidOperationException("untrusted");
            public override TransitionDescriptor[] GetEdges() => new[]
            {
                new TransitionDescriptor(typeof(GameplayState), "same"),
                new TransitionDescriptor(typeof(SettingsState), "options"),
                new TransitionDescriptor(typeof(MainState), "back")
            };
            public UniTask PrepareInPlaceAsync(SceneTransitionContext request) => UniTask.CompletedTask;
            public void CommitInPlace(SceneTransitionContext request) { }
            public UniTask AbortInPlaceAsync(SceneTransitionContext request) => UniTask.CompletedTask;
        }

        private abstract class CountModule<T> : IEmberModule where T : new()
        {
            public static int Created, Started, Stopped;
            public static T Instance { get { Created++; return new T(); } }
            public void OnInit() => Started++;
            public void OnDestroy() => Stopped++;
            public void ResetModuleData() { }
        }

        // 开放泛型不会进入旧工程的程序集扫描，仅在显式许可闭合类型时可实例化。
        [EmberModule(ModulePhase.Global)]
        private sealed class GlobalProbe<T> : CountModule<GlobalProbe<T>> { }

        [EmberModule(ModulePhase.Gameplay)]
        private sealed class GameProbe<T> : CountModule<GameProbe<T>> { }

        private sealed class ModePort : IEmberTransitionScenes
        {
            public int Loads, Releases;
            public string Released;
            public bool Borrow;
            public bool IsSceneLoaded(string scene) => true;
            public UniTask<EmberTransitionSceneLoad> LoadForTransitionAsync(string scene, CancellationToken cancellation)
            {
                Loads++;
                return UniTask.FromResult(new EmberTransitionSceneLoad(!Borrow));
            }
            public UniTask UnloadForTransitionAsync(string scene) { Released = scene; Releases++; return UniTask.CompletedTask; }
            public void SetCurrentScene(string scene) { }
        }

        [UnityTest]
        public IEnumerator ModeRoutesFreezeAndSurviveSameDomainRestart()
        {
            EmberModeSession previous = null;
            foreach (var mode in new[] { EmberSceneMode.Example, EmberSceneMode.Production, EmberSceneMode.Example })
            {
                bool demo = mode == EmberSceneMode.Example;
                string path = demo ? "ModeLobby" : "Prod";
                var scene = UnityEngine.SceneManagement.SceneManager.CreateScene(path);
                var config = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
                var root = new GameObject("Mode test");
                root.SetActive(false);
                var launcher = root.AddComponent<GameLauncher>();
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                void Set(string field, object value) => typeof(GameLauncher).GetField(field, flags).SetValue(launcher, value);
                try
                {
                    config.Mode = mode;
                    var proof = Proof(config, "ModeLobby");
                    proof.Launcher = launcher;
                    Set("_modeRequired", true);
                    Set("_modeSchema", 1);
                    Set("_modeProject", "fixture");
                    Set("_modeConfig", config);
                    var init = new ProbeInit();
                    int calls = 0, loads = 0, guards = 0;
                    int global = GlobalProbe<int>.Created, gameplay = GameProbe<int>.Created;
                    var modules = new[] { typeof(GlobalProbe<int>), typeof(GameProbe<int>) };
                    EmberSceneModeBootstrap.RegisterProof(new ModeProof { Value = proof });
                    EmberSceneModeBootstrap.RegisterFactories("fixture", 1, snapshot => new EmberModeFactories
                    {
                        Mode = snapshot.Mode, Modules = modules, Guard = _ => guards++,
                        Init = () => { calls++; return init; },
                        Main = () => { calls++; return new Lobby(); },
                        Gameplay = () => { calls++; return new ModeGame(); },
                        Settings = () => { calls++; return new SettingsState(); }
                    });
                    typeof(GameLauncher).GetMethod("InitializeLauncher", flags).Invoke(launcher, new object[] { "Assets/Boot.unity" });
                    var machine = launcher.Fsm;
                    var session = machine.ModeSession;
                    Assert.AreEqual(4, calls);
                    modules[0] = typeof(GlobalProbe<bool>);
                    var collector = EmberModuleCollector.Instance;
                    collector.InitPhase(ModulePhase.Global);
                    Assert.IsFalse(collector.IsModuleEnabled<GlobalProbe<bool>>());
                    Assert.IsTrue(collector.IsModuleEnabled<GameProbe<int>>());
                    Assert.AreEqual(global + 1, GlobalProbe<int>.Started);
                    Assert.AreEqual(gameplay + 1, GameProbe<int>.Created);
                    Assert.Zero(GlobalProbe<bool>.Created + GameProbe<bool>.Created);
                    Set("_booted", true);
                    typeof(GameLauncher).GetMethod("OnBootStart", flags).Invoke(launcher, null);
                    Assert.AreEqual(2, guards);
                    config.Mode = demo ? EmberSceneMode.Production : EmberSceneMode.Example;
                    config.Extras = Array.Empty<EmberSceneExtra>();
                    var port = new ModePort();
                    machine.OnSceneTransitionAsync = new EmberSceneTransitionRunner(port).RunAsync;
                    machine.LoadInitialScene = (name, token) => { loads++; return UniTask.FromResult(true); };
                    machine.ReleaseInitialScene = name => UniTask.CompletedTask;
                    void Check(EmberTransitionOperation operation, EmberTransitionStatus status = EmberTransitionStatus.Completed)
                    {
                        Assert.IsTrue(operation.Completion.IsCompleted);
                        Assert.AreEqual(status, operation.Completion.Result.Status, operation.Completion.Result.Error);
                        if (status == EmberTransitionStatus.Completed)
                        {
                            Assert.IsTrue(operation.WhenPrepared.IsCompleted && operation.WhenRunning.IsCompleted &&
                                operation.WhenInteractive.IsCompleted);
                            Assert.AreEqual(status, operation.WhenPrepared.Result.Status);
                            Assert.AreEqual(status, operation.WhenRunning.Result.Status);
                            Assert.AreEqual(status, operation.WhenInteractive.Result.Status);
                        }
                    }
                    Check(machine.RequestTransitionTo<MainState>(skipSceneLoad: true), EmberTransitionStatus.Rejected);
                    yield return init.Load(machine).ToCoroutine();
                    Assert.AreEqual(path, machine.CurrentScenePath);
                    Assert.AreEqual(1, loads);
                    Check(machine.RequestGameplayExtra(previous, "both"), EmberTransitionStatus.Rejected);
                    Check(machine.RequestGameplayExtra(session, "aux"), EmberTransitionStatus.Rejected);
                    if (!demo)
                    {
                        Check(machine.RequestGameplayExtra(session, "demo"), EmberTransitionStatus.Rejected);
                        port.Borrow = true;
                        Check(machine.RequestPush<SettingsState>(), EmberTransitionStatus.PreparationFailed);
                        Assert.AreEqual(0, port.Releases);
                        port.Borrow = false;
                    }
                    var game = machine.GetState<ModeGame>();
                    game.Fail = true;
                    foreach (var borrow in new[] { true, false })
                    {
                        int before = port.Releases;
                        port.Borrow = borrow;
                        Check(machine.RequestTransitionTo<GameplayState>(), EmberTransitionStatus.PreparationFailed);
                        Assert.AreEqual(before + (borrow ? 0 : 1), port.Releases);
                        Assert.AreEqual(path, machine.CurrentScenePath);
                    }
                    game.Fail = false;
                    foreach (string backing in new[] { path, "Both" })
                    {
                        if (backing == "Both")
                        {
                            Check(machine.RequestGameplayExtra(session, "both"));
                            Check(machine.RequestInPlace<GameplayState>());
                        }
                        int released = port.Releases;
                        Check(machine.RequestTransitionTo<SettingsState>());
                        Assert.AreEqual(demo ? backing : "Overlay", machine.CurrentScenePath);
                        Check(machine.RequestTransitionTo<MainState>(), EmberTransitionStatus.Rejected);
                        Check(machine.RequestPop());
                        Assert.AreEqual(backing, machine.CurrentScenePath);
                        Assert.AreEqual(released + (demo ? 0 : 1), port.Releases);
                    }
                    Check(machine.RequestTransitionTo<MainState>());
                    Check(machine.RequestTransitionTo<GameplayState>());
                    Assert.AreEqual(demo ? "Game" : "World", machine.CurrentScenePath);
                    machine.OnSceneTransitionAsync = null;
                    Check(machine.RequestTransitionTo<MainState>(), EmberTransitionStatus.Rejected);
                    previous = session;
                }
                finally
                {
                    typeof(GameLauncher).GetMethod("ShutdownFramework", flags).Invoke(launcher, new object[] { EmberStopReason.Quit });
                    Object.Destroy(root);
                    Object.Destroy(config);
                    UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
                }
                Assert.IsFalse(previous.IsCurrent);
                Assert.AreEqual(GlobalProbe<int>.Started, GlobalProbe<int>.Stopped);
                Assert.AreEqual(GameProbe<int>.Started, GameProbe<int>.Stopped);
                for (int i = 0; i < 60 && scene.isLoaded; i++) yield return null;
                Assert.IsFalse(scene.isLoaded);
            }
        }

        [Test]
        public void ModeStartupRejectsLostDeclarationsReplayAndBrokenFactories()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var root = new GameObject("Mode failures");
            root.SetActive(false);
            var launcher = root.AddComponent<GameLauncher>();
            var config = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            config.Mode = EmberSceneMode.Production;
            var proof = Proof(config, "Lobby");
            proof.Launcher = launcher;
            var source = new ModeProof { Value = proof };
            void Set(string field, object value) => typeof(GameLauncher).GetField(field, flags).SetValue(launcher, value);
            Set("_modeProject", "fixture");
            Set("_modeSchema", 1);
            Set("_modeConfig", config);
            try
            {
                for (int index = -5; index <= 9; index++)
                {
                    if (index != 9) proof.Token = Guid.NewGuid().ToString("N");
                    Set("_modeRequired", index != -5);
                    int calls = 0;
                    T Make<T>(T state) where T : class
                    {
                        calls++;
                        if (calls == index) throw new InvalidOperationException("broken factory");
                        return calls + 4 == index ? null : state;
                    }
                    if (index != -4) EmberSceneModeBootstrap.RegisterProof(source);
                    if (index == -2) EmberSceneModeBootstrap.RegisterProof(source);
                    if (index != -3)
                        EmberSceneModeBootstrap.RegisterFactories("fixture", 1, snapshot => new EmberModeFactories
                        {
                            Mode = index == -1 ? EmberSceneMode.Example : snapshot.Mode, Modules = Array.Empty<Type>(),
                            Guard = _ => { if (index == 0) throw new InvalidOperationException("stale trial"); },
                            Init = () => Make(new ProbeInit()), Main = () => Make(new Lobby()),
                            Gameplay = () => Make(new ModeGame()), Settings = () => Make(new SettingsState())
                        });
                    try
                    {
                        var error = Assert.Throws<TargetInvocationException>(() => typeof(GameLauncher)
                            .GetMethod("InitializeLauncher", flags).Invoke(launcher, new object[] { "Assets/Boot.unity" }));
                        Assert.IsInstanceOf<InvalidOperationException>(error.InnerException);
                        Assert.AreEqual(index <= 0 || index == 9 ? 0 : (index - 1) % 4 + 1, calls);
                        Assert.IsFalse(launcher.IsInitialized);
                    }
                    finally
                    {
                        typeof(GameLauncher).GetMethod("ShutdownFramework", flags).Invoke(launcher, new object[] { EmberStopReason.Quit });
                        typeof(EmberSceneModeBootstrap).GetMethod("ClearPending", BindingFlags.NonPublic | BindingFlags.Static)
                            .Invoke(null, null);
                    }
                }
            }
            finally { Object.Destroy(root); Object.Destroy(config); }
        }

        private sealed class ModeHarness : IDisposable
        {
            private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
            private readonly GameObject _root = new("Mode ownership");
            private readonly EmberSceneModeConfig _config = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            public readonly GameLauncher Launcher;
            public readonly ModePort Port = new();
            public readonly ModeGame Game = new();
            public readonly ProbeInit Init = new();
            public EmberStateMachine Machine => Launcher.Fsm;
            public int Loads, Released;

            public ModeHarness()
            {
                _root.SetActive(false);
                Launcher = _root.AddComponent<GameLauncher>();
            }

            public void Start(string path, UniTask<bool> load)
            {
                var proof = Proof(_config, path);
                proof.Launcher = Launcher;
                void Set(string key, object value) => typeof(GameLauncher).GetField(key, Flags).SetValue(Launcher, value);
                Set("_modeRequired", true);
                Set("_modeProject", "fixture");
                Set("_modeSchema", 1);
                Set("_modeConfig", _config);
                EmberSceneModeBootstrap.RegisterProof(new ModeProof { Value = proof });
                EmberSceneModeBootstrap.RegisterFactories("fixture", 1, _ => new EmberModeFactories
                {
                    Modules = Array.Empty<Type>(), Init = () => Init, Main = () => new Lobby(),
                    Gameplay = () => Game, Settings = () => new SettingsState()
                });
                try
                {
                    typeof(GameLauncher).GetMethod("InitializeLauncher", Flags).Invoke(Launcher, new object[] { "Assets/Boot.unity" });
                }
                catch
                {
                    typeof(EmberSceneModeBootstrap).GetMethod("ClearPending", BindingFlags.NonPublic | BindingFlags.Static)
                        .Invoke(null, null);
                    throw;
                }
                Set("_booted", true);
                typeof(GameLauncher).GetMethod("OnBootStart", Flags).Invoke(Launcher, null);
                Machine.OnSceneTransitionAsync = new EmberSceneTransitionRunner(Port).RunAsync;
                Machine.LoadInitialScene = (name, token) => { Loads++; return load; };
                Machine.ReleaseInitialScene = name => { Released++; return UniTask.CompletedTask; };
                typeof(InitState).GetMethod("StartInitialLoad", Flags).Invoke(Init, new object[] { Machine });
            }

            public void Stop() => typeof(GameLauncher).GetMethod("ShutdownFramework", Flags)
                .Invoke(Launcher, new object[] { EmberStopReason.Quit });

            public void Dispose()
            {
                Stop();
                Object.Destroy(_root);
                Object.Destroy(_config);
            }
        }

        private static IEnumerator WithMain(Action<ModeHarness> check)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("Mode" + Guid.NewGuid().ToString("N"));
            try
            {
                using var rig = new ModeHarness();
                rig.Start(scene.name, UniTask.FromResult(true));
                for (int frame = 0; frame < 60 && rig.Machine.Current is InitState; frame++) yield return null;
                Assert.AreEqual(scene.name, rig.Machine.CurrentScenePath);
                check(rig);
            }
            finally { UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene); }
            for (int frame = 0; frame < 60 && scene.isLoaded; frame++) yield return null;
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator DiagnosticsAfterLauncherStart() => WithMain(rig =>
        {
            var startup = string.Join("\n", EmberDiagnostics.Startup.Rows);
            StringAssert.Contains("Launcher · Starting", startup);
            StringAssert.Contains("发现 GetTypes", startup);
            bool hadUpdater = EmberUpdateManager.IsValid;
            EmberDiagnostics.Collect(true);
            try
            {
                var tick = typeof(GameLauncher).GetMethod("OnBootUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
                tick.Invoke(rig.Launcher, null);
                tick.Invoke(rig.Launcher, null);
                Assert.AreEqual(3, EmberDiagnostics.Samples.Count);
                foreach (var pair in EmberDiagnostics.Samples)
                {
                    var sample = pair.Value;
                    Assert.AreEqual(2, sample.Count);
                    Assert.GreaterOrEqual(sample.Peak, sample.Total / 2);
                    Assert.GreaterOrEqual(sample.MaxAllocations, sample.Allocations / 2d);
                    TestContext.WriteLine($"{pair.Key} ×2 peak={sample.Peak:F5} ms GC.Alloc={sample.MaxAllocations}");
                }
                rig.Game.Fail = true;
                var op = rig.Machine.RequestTransitionTo<GameplayState>();
                Assert.AreEqual(EmberTransitionStatus.PreparationFailed, op.Completion.Result.Status);
                StringAssert.Contains("PreparationFailed", string.Join("\n", EmberDiagnostics.Scenes.Rows));
                TestContext.WriteLine(startup + "\n" + string.Join("\n", EmberDiagnostics.Scenes.Rows));
            }
            finally
            {
                EmberDiagnostics.Collect(false);
                if (!hadUpdater) EmberUpdateManager.Destroy();
            }
        });
#endif

        [UnityTest]
        public IEnumerator ModePrepareAndAbortCannotRedirectRelease() => WithMain(rig =>
        {
            var machine = rig.Machine;
            string main = machine.CurrentScenePath;
            foreach (string step in new[] { "prepare", "abort", "cancel", "return" })
            foreach (bool borrowed in new[] { false, true })
            {
                rig.Port.Borrow = borrowed;
                int before = rig.Port.Releases;
                int aborted = rig.Game.Aborts;
                rig.Game.DuringPrepare = context =>
                {
                    if (step != "abort") context.ToScene = main;
                    if (step == "prepare")
                    {
                        context.Type = TransitionType.InPlace;
                        context.ToState = context.FromState;
                    }
                    if (step == "cancel") machine.CancelTransition();
                    if (step == "prepare" || step == "abort") throw new InvalidOperationException("fixture");
                };
                rig.Game.DuringAbort = context => context.ToScene = main;
                var operation = machine.RequestTransitionTo<GameplayState>();
                Assert.IsTrue(operation.Completion.IsCompleted);
                Assert.AreEqual(step == "cancel" || step == "return" ? EmberTransitionStatus.Cancelled :
                    EmberTransitionStatus.PreparationFailed, operation.Completion.Result.Status);
                Assert.AreEqual(before + (borrowed ? 0 : 1), rig.Port.Releases);
                Assert.AreEqual(aborted + 1, rig.Game.Aborts);
                if (!borrowed) Assert.AreEqual("Game", rig.Port.Released, step);
                Assert.AreEqual(main, machine.CurrentScenePath);
            }
        });

        [UnityTest]
        public IEnumerator ModeCommitFailureStopsTicksAndRetainsScene() => WithMain(rig =>
        {
            var machine = rig.Machine;
            var session = machine.ModeSession;
            rig.Game.FailCommit = true;
            var operation = machine.RequestTransitionTo<GameplayState>();
            Assert.IsTrue(operation.Completion.IsCompleted);
            Assert.AreEqual(EmberTransitionStatus.CommitFailed, operation.Completion.Result.Status);
            Assert.AreSame(rig.Game, machine.Current);
            Assert.Zero(rig.Port.Releases);
            foreach (string method in new[] { "OnBootUpdate", "OnBootFixedUpdate", "OnBootLateUpdate" })
                typeof(GameLauncher).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(rig.Launcher, null);
            Assert.Zero(rig.Game.Ticks);
            Assert.IsFalse(rig.Launcher.IsInitialized);
            Assert.IsFalse(session.IsCurrent);
            Assert.AreEqual(EmberTransitionStatus.Stopped, machine.RequestTransitionTo<MainState>().Completion.Result.Status);
            rig.Stop();
            Assert.IsNull(rig.Launcher.Fsm);
        });

        [UnityTest]
        public IEnumerator ModeStopDrainsDelayedAcquisitionBeforeRestart()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("Mode" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (bool acquired in new[] { true, false })
                {
                    using var rig = new ModeHarness();
                    var gate = new UniTaskCompletionSource<bool>();
                    try
                    {
                        rig.Start(scene.name, gate.Task);
                        for (int frame = 0; frame < 60 && rig.Loads == 0; frame++) yield return null;
                        Assert.AreEqual(1, rig.Loads);
                        var old = rig.Machine.ModeSession;
                        rig.Stop();
                        Assert.IsFalse(old.IsCurrent);
                        using (var blocked = new ModeHarness())
                        {
                            var error = Assert.Throws<TargetInvocationException>(() => blocked.Start(scene.name, UniTask.FromResult(true)));
                            StringAssert.Contains("未排空", error.InnerException.Message);
                            Assert.Zero(blocked.Init.Entries);
                        }
                        gate.TrySetResult(acquired);
                        for (int frame = 0; frame < 5; frame++) yield return null;
                        Assert.AreEqual(acquired ? 1 : 0, rig.Released);
                        using var fresh = new ModeHarness();
                        fresh.Start(scene.name, UniTask.FromResult(true));
                        for (int frame = 0; frame < 60 && fresh.Machine.Current is InitState; frame++) yield return null;
                        Assert.AreEqual(scene.name, fresh.Machine.CurrentScenePath);
                        Assert.AreEqual(EmberTransitionStatus.Rejected,
                            fresh.Machine.RequestGameplayExtra(old, "both").Completion.Result.Status);
                        Assert.AreEqual(EmberLifetimeState.Faulted, rig.Launcher.Lifetime.State);
                    }
                    finally { gate.TrySetResult(acquired); }
                }
            }
            finally { UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene); }
            for (int frame = 0; frame < 60 && scene.isLoaded; frame++) yield return null;
        }

        private sealed class ProbeLauncher : GameLauncher
        {
            public int Fail, Starts, Updates, Late, Fixed;
            public readonly ProbeInit Init = new();
            public readonly Lobby Main = new();
            public readonly GameplayState Game = new();
            public readonly SettingsState Settings = new();
            private T Factory<T>(int index, T state) =>
                Fail == index ? throw new InvalidOperationException("factory-" + index) : state;
            protected override InitState CreateInitState() => Factory(1, Init);
            protected override MainState CreateMainState() => Factory(2, Main);
            protected override GameplayState CreateGameplayState() => Factory(3, Game);
            protected override SettingsState CreateSettingsState() => Factory(4, Settings);
            protected override void OnBootStart() { Starts++; base.OnBootStart(); }
            protected override void OnBootUpdate() { Updates++; base.OnBootUpdate(); }
            protected override void OnBootLateUpdate() { Late++; base.OnBootLateUpdate(); }
            protected override void OnBootFixedUpdate() { Fixed++; base.OnBootFixedUpdate(); }
        }

        [UnityTest]
        public IEnumerator DefaultAwakeRejectsUnexpectedDeclaration()
        {
            var expectation = typeof(GameLauncher).GetField("_expected", BindingFlags.Static | BindingFlags.NonPublic);
            var saved = expectation.GetValue(null);
            foreach (var branch in new[] { "default", "unmarked" })
            {
                var root = new GameObject(branch);
                root.SetActive(false);
                try
                {
                    expectation.SetValue(null, null);
                    var launcher = root.AddComponent<ProbeLauncher>();
                    bool valid = branch == "default";
                    if (!valid) GameLauncher.ExpectLauncher<ProbeLauncher>();
                    if (!valid) LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("启动器重复或类型不符"));
                    root.SetActive(true);
                    for (int frame = 0; frame < 30 && launcher.Updates < 2; frame++) yield return null;
                    Assert.Greater(launcher.Updates, 0);
                    Assert.AreEqual(valid ? 1 : 0, launcher.Init.Entries, branch);
                    if (valid)
                    {
                        Assert.IsTrue(launcher.IsInitialized);
                        Assert.Greater(launcher.Init.Ticks, 0);
                        Assert.IsNull(launcher.Fsm.ModeSession);
                        Assert.AreEqual(4, launcher.Fsm.RegisteredStates.Count);
                        Assert.AreSame(launcher.Init, launcher.Fsm.Current);
                        Assert.AreSame(launcher.Main, launcher.Fsm.GetState<MainState>());
                        Assert.AreSame(launcher.Game,
                            launcher.Fsm.GetState<GameplayState>());
                        Assert.AreSame(launcher.Settings, launcher.Fsm.GetState<SettingsState>());
                    }
                    else
                    {
                        Assert.IsNull(launcher.Fsm);
                        Assert.Zero(launcher.Init.Ticks);
                    }
                }
                finally { expectation.SetValue(null, saved); Object.Destroy(root); }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator FactoryFailuresBlockStartAndTicks()
        {
            for (int i = 1; i <= 4; i++)
            {
                var root = new GameObject("Failure probe");
                try
                {
                    root.SetActive(false);
                    var launcher = root.AddComponent<ProbeLauncher>();
                    launcher.Fail = i;
                    LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("factory-" + i));
                    root.SetActive(true);
                    for (int frame = 0; frame < 60 && (launcher.Fixed == 0 || launcher.Late == 0); frame++)
                        yield return null;
                    Assert.AreEqual(1, launcher.Starts);
                    Assert.Greater(launcher.Updates, 0);
                    Assert.Greater(launcher.Fixed, 0);
                    Assert.Greater(launcher.Late, 0);
                    Assert.AreEqual(0, launcher.Init.Entries + launcher.Init.Ticks);
                    Assert.IsNull(launcher.Fsm);
                    Assert.IsFalse(launcher.IsInitialized);
                    Assert.IsTrue(launcher.Lifetime.Cancellation.IsCancellationRequested);
                    Assert.IsNull(GameLauncher.CurrentLifetime);
                }
                finally { Object.DestroyImmediate(root); }
            }
        }

        [UnityTest]
        public IEnumerator InitialLoadTransfersOrReleasesOwnership()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("ProbeLobby" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var mode in new[] { "success", "busy", "failure", "borrowed", "missing", "throw", "empty",
                    "unloaded", "late", "background", "legacy" })
                    yield return ExerciseLoad(scene.name, mode);
            }
            finally { UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene); }
            for (int i = 0; i < 60 && scene.isLoaded; i++) yield return null;
            Assert.IsFalse(scene.isLoaded);
        }

        private static IEnumerator ExerciseLoad(string path, string mode)
        {
            var root = new GameObject("Load probe " + mode);
            var gate = new UniTaskCompletionSource<bool>();
            var bg = new UniTaskCompletionSource();
            Action callback = null;
            try
            {
                var launcher = root.AddComponent<ProbeLauncher>();
                yield return null;
                var machine = launcher.Fsm;
                var main = launcher.Main;
                Assert.AreSame(launcher.Init, machine.Current);
                Assert.AreSame(main, machine.GetState<MainState>());
                Assert.AreSame(launcher.Game, machine.GetState<GameplayState>());
                Assert.AreSame(launcher.Settings, machine.GetState<SettingsState>());
                main.Path = mode == "empty" ? "" : mode == "unloaded" ? path + "Absent" : path;
                if (mode == "background") main.Background = bg;
                int loads = 0, releases = 0, transitions = 0;
                bool skip = false;
                var token = launcher.Lifetime.Cancellation;
                machine.LoadInitialScene = (name, cancellation) =>
                {
                    loads++;
                    Assert.AreEqual(main.Path, name);
                    Assert.AreEqual(token, cancellation);
                    Assert.AreEqual(1, main.Backgrounds);
                    if (mode == "throw") throw new InvalidOperationException("port-error");
                    return mode == "late" ? gate.Task : UniTask.FromResult(mode != "borrowed" && mode != "unloaded");
                };
                machine.ReleaseInitialScene = name =>
                {
                    Assert.AreEqual(path, name);
                    releases++;
                    return UniTask.CompletedTask;
                };
                if (mode == "legacy" || mode == "missing") machine.LoadInitialScene = null;
                if (mode == "legacy") machine.LoadSceneAsync = (_, done) => callback = done;
                machine.OnSceneTransitionAsync = async context =>
                {
                    transitions++;
                    if (transitions == 1) skip = context.SkipSceneLoad;
                    if (mode == "failure" || mode == "borrowed") throw new InvalidOperationException("bridge-error");
                    if (mode == "busy") await bg.Task;
                    await context.PrepareAsync();
                    context.Proceed();
                };
                if (mode == "busy") machine.RequestTransitionTo<GameplayState>();
                var error = mode switch
                {
                    "busy" => "Main 转场失败 Busy", "failure" or "borrowed" => "Main 转场失败",
                    "missing" => "未绑定首载接口", "throw" => "port-error", "empty" => "Main 状态或路径缺失",
                    "unloaded" => "首载未完成", _ => null
                };
                if (error != null) LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(error));
                var task = launcher.Init.Load(machine).AsTask();
                if (mode == "late" || mode == "background" || mode == "legacy")
                {
                    for (int i = 0; i < 30 && loads == 0 && callback == null && main.Backgrounds == 0; i++) yield return null;
                    Assert.IsFalse(task.IsCompleted);
                    Assert.AreEqual(1, main.Backgrounds);
                    if (mode == "legacy") Assert.NotNull(callback);
                    Object.DestroyImmediate(root);
                    Assert.IsTrue(token.IsCancellationRequested);
                    gate.TrySetResult(true);
                }
                for (int i = 0; i < 60 && !task.IsCompleted; i++) yield return null;
                Assert.IsTrue(task.IsCompleted, mode);
                task.GetAwaiter().GetResult();
                callback?.Invoke();
                bg.TrySetResult();
                yield return null;
                Assert.AreEqual(mode is "busy" or "failure" or "late" ? 1 : 0, releases, mode);
                Assert.AreEqual(mode is "empty" or "missing" or "legacy" or "background" ? 0 : 1, loads, mode);
                Assert.AreEqual(mode == "success" ? 1 : 0, main.Entries, mode);
                if (mode != "success") yield break;
                Assert.IsTrue(skip);
                Assert.AreSame(main, machine.Current);
                for (int i = 0; i < 2; i++)
                {
                    machine.RequestPush<SettingsState>();
                    Assert.AreSame(launcher.Settings, machine.Current);
                    machine.RequestPop();
                    Assert.AreSame(main, machine.Current);
                    machine.RequestTransitionTo<GameplayState>();
                    Assert.AreSame(launcher.Game, machine.Current);
                    machine.RequestTransitionTo<MainState>();
                    Assert.AreSame(main, machine.Current);
                }
                Assert.AreEqual(1, loads);
                main.OnExit();
            }
            finally
            {
                if (root) Object.DestroyImmediate(root);
                gate.TrySetResult(true);
                bg.TrySetResult();
            }
        }

        [UnityTest]
        public IEnumerator WrongLauncherAwakeCannotStartOrTick()
        {
            var expected = typeof(GameLauncher).GetField("_expected", BindingFlags.NonPublic | BindingFlags.Static);
            var previous = expected.GetValue(null);
            var root = new GameObject("Wrong launcher fixture");
            try
            {
                GameLauncher.ExpectLauncher<GameLauncher>();
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("启动器重复或类型不符"));
                var launcher = root.AddComponent<GameLauncher>();
                yield return null;
                Assert.That(launcher.Fsm, Is.Null);
                Assert.That(launcher.Lifetime, Is.Null);
                Assert.That(launcher.IsInitialized, Is.False);
            }
            finally
            {
                expected.SetValue(null, previous);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RegisteredMainAndOpeningAreScopedToEntry()
        {
            var machine = new EmberStateMachine();
            var main = new Lobby();
            machine.Register(main);
            Assert.That(machine.GetState<MainState>().ScenePath, Is.EqualTo("ProjectLobby"));
            main.OnEnter(null);
            main.OnExit();
            EmberEventBus.OnNext(EmberBroadcastEvent.OpeningAnimationEnd);
            Assert.That(main.Count, Is.Zero);
            main.OnEnter(null);
            try
            {
                EmberEventBus.OnNext(EmberBroadcastEvent.OpeningAnimationEnd);
                EmberEventBus.OnNext(EmberBroadcastEvent.OpeningAnimationEnd);
                Assert.That(main.Count, Is.EqualTo(1));
            }
            finally { main.OnExit(); }
        }
    }

    public sealed class EmberTransitionLoadingTests
    {
        private EUIViewEngine _engine;
        private EUIManager _ui;
        private GameObject _root, _pageObject;
        private EUIPage _page;
        private EUIPageDef _def, _previousDefault;
        private Func<SceneTransitionContext, Func<UniTask>, UniTask> _previousWrapper;
        private EUIViewEngine _previousEngine;
        private EUIManager _previousManager;

        [SetUp]
        public void Setup()
        {
            _previousWrapper = SceneCoordinator.WrapTransitionAsync;
            _previousDefault = EUIManager.DefaultLoadingPageDef;
            _root = new GameObject("TransitionLoadingTest", typeof(RectTransform));
            _pageObject = new GameObject("TestCurtain", typeof(RectTransform), typeof(CanvasGroup), typeof(Canvas));
            _page = new EUIPage(_pageObject);
            _engine = new EUIViewEngine();
            Set(_engine, "_uiRoot", _root.transform);
            Set(_engine, "_pageContext", new EUIPageContext(_engine));
            Set(_engine, "_initialized", true);
            _engine.AutoAdjustCanvasScaler = false;
            _ui = new EUIManager();
            var engineInstance = typeof(EmberSingleton<EUIViewEngine>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
            var managerInstance = typeof(EmberSingleton<EUIManager>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
            _previousEngine = (EUIViewEngine)engineInstance.GetValue(null);
            _previousManager = (EUIManager)managerInstance.GetValue(null);
            engineInstance.SetValue(null, _engine); managerInstance.SetValue(null, _ui);
            ((IEmberManager)_ui).Init();
            Set(_ui, "_viewEngine", _engine);
            _def = new EUIPageDef("test/curtain", UILayer.TopMost, PageType.TopMost);
            EUIManager.DefaultLoadingPageDef = _def;
            SeedPreloaded();
        }

        [TearDown]
        public void Teardown()
        {
            ((IEmberManager)_ui).Destroy();
            SceneCoordinator.WrapTransitionAsync = _previousWrapper;
            EUIManager.DefaultLoadingPageDef = _previousDefault;
            typeof(EUIPage).GetMethod("MarkDisposed", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_page, null);
            Object.DestroyImmediate(_pageObject);
            Object.DestroyImmediate(_root);
            typeof(EmberSingleton<EUIViewEngine>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _previousEngine);
            typeof(EmberSingleton<EUIManager>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, _previousManager);
        }

        [UnityTest]
        public IEnumerator StopDuringPreparationReleasesCurtainBeforeManagersAreDestroyed()
        {
            var scenes = new Scenes();
            var gate = new UniTaskCompletionSource();
            bool preparing = false;
            var fsm = Build(scenes, context => { preparing = true; return gate.Task; });
            var operation = fsm.RequestTransitionTo<Destination>();
            for (int i = 0; i < 150 && !preparing; i++) { Pump(); yield return null; }
            Assert.That(preparing, Is.True);
            var stop = fsm.StopTransitionsAsync();
            typeof(EUIManager).GetMethod("StopSessionPresentation", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_ui, null);
            Assert.That(_page.IsOpened, Is.False);
            Assert.That(stop.IsCompleted, Is.False);
            gate.TrySetResult();
            // The business update loop is stopped: cleanup must not require Pump().
            for (int i = 0; i < 150 && !stop.IsCompleted; i++) yield return null;
            Assert.That(stop.IsCompleted, Is.True);
            Assert.That(operation.CanInteract, Is.False);
            Assert.That(scenes.OldLoaded, Is.True);
            Assert.That(scenes.NewLoaded, Is.False);
        }

        [UnityTest]
        public IEnumerator PreparationFailure_ClosesRealCurtainAndRetainsOldScene()
        {
            var scenes = new Scenes();
            var fsm = Build(scenes, context => throw new InvalidOperationException("prepare failed"));
            var operation = fsm.RequestTransitionTo<Destination>();
            yield return PumpUntil(operation.Completion);
            Assert.That(operation.Completion.Result.Status, Is.EqualTo(EmberTransitionStatus.PreparationFailed));
            Assert.That(_page.IsOpened, Is.False);
            Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
            Assert.That(scenes.OldLoaded, Is.True);
            Assert.That(scenes.NewLoaded, Is.False);
        }

        [UnityTest]
        public IEnumerator CancelledPreparation_ClosesCurtainDespiteCancelledToken()
        {
            var scenes = new Scenes();
            var ready = new UniTaskCompletionSource();
            bool preparing = false;
            var fsm = Build(scenes, context => { preparing = true; return ready.Task; });
            var operation = fsm.RequestTransitionTo<Destination>();
            for (int i = 0; i < 100 && !preparing; i++) { Pump(); yield return null; }
            Assert.That(preparing, Is.True);
            Assert.That(_page.IsOpened, Is.True);
            operation.Cancel(); ready.TrySetResult();
            yield return PumpUntil(operation.Completion);
            Assert.That(operation.Completion.Result.Status, Is.EqualTo(EmberTransitionStatus.Cancelled));
            Assert.That(_page.IsOpened, Is.False);
            Assert.That(scenes.OldLoaded, Is.True);
        }

        [UnityTest]
        public IEnumerator Success_CompletionIncludesCurtainClose()
        {
            var scenes = new Scenes();
            var fsm = Build(scenes, context =>
            {
                Assert.That(_page.IsOpened, Is.True);
                Assert.That(scenes.OldLoaded, Is.True);
                return UniTask.CompletedTask;
            });
            var operation = fsm.RequestTransitionTo<Destination>();
            yield return PumpUntil(operation.Completion);
            Assert.That(operation.Completion.Result.Status, Is.EqualTo(EmberTransitionStatus.Completed));
            Assert.That(_page.IsOpened, Is.False);
            Assert.That(scenes.NewLoaded, Is.True);
            Assert.That(scenes.OldLoaded, Is.False);
            Assert.That(operation.IsPrepared, Is.True);
            Assert.That(operation.IsRunning, Is.True);
            Assert.That(operation.CanInteract, Is.True);
        }

        [UnityTest]
        public IEnumerator OuterCurtain_InnerCompletionDoesNotGrantInteraction()
            => OuterCurtain(false, false);

        [UnityTest]
        public IEnumerator OuterCurtain_SkipSceneLoadStillWaitsForOwner()
            => OuterCurtain(true, false);

        [UnityTest]
        public IEnumerator OuterCurtain_OuterFailureDoesNotGrantInteraction()
            => OuterCurtain(false, true);

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator DiagnoseOuterCurtain()
        {
            EmberDiagnostics.Reset(true);
            EmberDiagnostics.Collect(true);
            try
            {
                yield return OuterCurtain(false, false, true);
                var rows = string.Join("\n", EmberDiagnostics.Scenes.Rows);
                TestContext.WriteLine(rows);
                StringAssert.Contains("外部持幕", rows);
                StringAssert.Contains("等待展示所有者揭幕", rows);
                StringAssert.Contains("揭幕完成", rows);
                StringAssert.Contains("可交互", rows);
                StringAssert.Contains("无持幕会话", CurtainRows());
            }
            finally { EmberDiagnostics.Reset(false); }
        }

        private string CurtainRows() => string.Join("\n", (System.Collections.Generic.IEnumerable<string>)
            typeof(EUIManager).GetMethod("ObserveRequests", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_ui, null));
#endif
        private IEnumerator OuterCurtain(bool skipSceneLoad, bool failOuter, bool diagnose = false)
        {
            var scenes = new Scenes { NewLoaded = skipSceneLoad };
            var fsm = Build(scenes, context => UniTask.CompletedTask);
            var release = new UniTaskCompletionSource();
            EmberTransitionOperation operation = null;
            var outer = _ui.RunWithLoadingAsync(_def, null, async () =>
            {
                operation = fsm.RequestTransitionTo<Destination>(skipSceneLoad: skipSceneLoad);
                Assert.That((await operation.Completion).Status, Is.EqualTo(EmberTransitionStatus.Completed));
                await release.Task;
                if (failOuter) throw new InvalidOperationException("outer failed after commit");
            }).AsTask();
            for (int i = 0; i < 150 && (operation == null || !operation.Completion.IsCompleted); i++)
            { Pump(); yield return null; }
            Assert.That(operation, Is.Not.Null);
            Assert.That(operation.Completion.IsCompleted, Is.True);
            Assert.That(operation.IsRunning, Is.True);
            Assert.That(operation.WhenInteractive.IsCompleted, Is.False);
            Assert.That(_page.IsOpened, Is.True);
#if UNITY_EDITOR
            if (diagnose)
            {
                var rows = CurtainRows();
                TestContext.WriteLine(rows);
                StringAssert.Contains("持幕  test/curtain", rows);
                StringAssert.Contains("Covered", rows);
                StringAssert.Contains($"外部 · 最近请求 #{operation.RequestId}", rows);
            }
#endif
            release.TrySetResult();
            yield return PumpUntil(outer);
            Assert.That(_page.IsOpened, Is.False);
            Assert.That(outer.IsFaulted, Is.EqualTo(failOuter));
            if (failOuter) Assert.That(outer.Exception.ToString(), Does.Contain("outer failed"));
            Assert.That(operation.WhenInteractive.IsCompleted, Is.True);
            Assert.That(operation.WhenInteractive.Result.Status, Is.EqualTo(failOuter
                ? EmberTransitionStatus.CleanupFailed : EmberTransitionStatus.Completed));
            Assert.That(operation.CanInteract, Is.EqualTo(!failOuter));
        }

        [UnityTest]
        public IEnumerator SlowPreparation_ExposesPendingBoundaryToLoading()
        {
            var scenes = new Scenes();
            var ready = new UniTaskCompletionSource();
            bool preparing = false;
            var fsm = Build(scenes, context => { preparing = true; return ready.Task; });
            var operation = fsm.RequestTransitionTo<Destination>();
            for (int i = 0; i < 150 && !preparing; i++) { Pump(); yield return null; }
            Assert.That(preparing && scenes.NewLoaded, Is.True);
            Assert.That(operation.IsPrepared, Is.False);
            Assert.That(operation.IsRunning, Is.False);
            Assert.That(operation.CanInteract, Is.False);
            Assert.That(_page.IsOpened, Is.True);
            ready.TrySetResult();
            yield return PumpUntil(operation.Completion);
            Assert.That(operation.CanInteract, Is.True);
        }

        [UnityTest]
        public IEnumerator ShutdownUnderOuterCurtain_FailsPendingInteraction()
        {
            var scenes = new Scenes();
            var fsm = Build(scenes, context => UniTask.CompletedTask);
            var release = new UniTaskCompletionSource();
            EmberTransitionOperation operation = null;
            var outer = _ui.RunWithLoadingAsync(_def, null, async () =>
            {
                operation = fsm.RequestTransitionTo<Destination>();
                await operation.Completion;
                await release.Task;
            }).AsTask();
            for (int i = 0; i < 150 && (operation == null || !operation.Completion.IsCompleted); i++)
            { Pump(); yield return null; }
            Assert.That(operation?.Completion.IsCompleted, Is.True);
            ((IEmberManager)_ui).Destroy();
            Assert.That(operation.WhenInteractive.IsCompleted, Is.True);
            Assert.That(operation.WhenInteractive.Result.Status, Is.EqualTo(EmberTransitionStatus.CleanupFailed));
            release.TrySetResult();
            yield return PumpUntil(outer);
            Assert.That(outer.IsFaulted, Is.True);
            Assert.That(outer.Exception, Is.Not.Null);
            Assert.That(operation.CanInteract, Is.False);
        }

        [UnityTest]
        public IEnumerator InPlace_UsesDefaultCurtainAndRetainsWorld()
        {
            var scenes = new Scenes(); var ready = new UniTaskCompletionSource();
            var state = new InPlaceHost { Prepare = request => ready.Task };
            var fsm = new EmberStateMachine(); fsm.Register(state); fsm.Start<InPlaceHost>();
            var runner = new EmberSceneTransitionRunner(scenes);
            fsm.OnSceneTransitionAsync = request => SceneCoordinator.WrapTransitionAsync(request, () => runner.RunAsync(request));
            var operation = fsm.RequestInPlace<InPlaceHost>();
            for (int i = 0; i < 100 && !state.Preparing; i++) { Pump(); yield return null; }
            Assert.That(state.Preparing, Is.True); Assert.That(_page.IsOpened, Is.True);
            Assert.That(operation.IsPrepared, Is.False); Assert.That(operation.CanInteract, Is.False);
            ready.TrySetResult(); yield return PumpUntil(operation.Completion);
            Assert.That(operation.Completion.Result.Status, Is.EqualTo(EmberTransitionStatus.Completed));
            Assert.That(operation.CanInteract, Is.True); Assert.That(_page.IsOpened, Is.False);
            Assert.That(state.Enters, Is.EqualTo(1)); Assert.That(state.Commits, Is.EqualTo(1));
            Assert.That(scenes.OldLoaded, Is.True); Assert.That(scenes.NewLoaded, Is.False);
        }

        [UnityTest]
        public IEnumerator ManualCurtain_HoldsWithoutSceneUntilExplicitReveal()
        {
            var session = _ui.BeginCurtain(_def);
            var covered = session.Covered.AsTask();
            yield return PumpUntil(covered);
            Assert.That(covered.IsCompletedSuccessfully, Is.True);
            for (int i = 0; i < 5; i++) { Pump(); yield return null; }
            Assert.That(session.State, Is.EqualTo(EUICurtainState.Covered));
            Assert.That(_page.IsOpened, Is.True);
            Assert.Throws<InvalidOperationException>(() => _ui.BeginCurtain(_def));
            var reveal = session.RevealAsync().AsTask();
            var duplicate = session.RevealAsync().AsTask();
            yield return PumpUntil(reveal);
            yield return PumpUntil(duplicate);
            Assert.That(reveal.IsCompletedSuccessfully && duplicate.IsCompletedSuccessfully, Is.True);
            Assert.That(_page.State, Is.EqualTo(PageState.Unloaded));
            Assert.That(_page.Logic, Is.Null);
            Assert.That(_engine.ActivePages.Count, Is.Zero);
            session.Dispose(); session.Cancel();
            Assert.That(_page.IsOpened, Is.False);
        }

        [UnityTest]
        public IEnumerator ManualCurtain_InPlaceInternalPauseFinishesBeforeReveal()
        {
            float previous = Time.timeScale;
            EUICurtainSession session = null;
            try
            {
                Time.timeScale = 0f;
                session = _ui.BeginCurtain(_def);
                yield return PumpUntil(session.Covered.AsTask());
                var state = new InPlaceHost { Prepare = request => UniTask.CompletedTask };
                var fsm = new EmberStateMachine(); fsm.Register(state); fsm.Start<InPlaceHost>();
                var scenes = new Scenes();
                var runner = new EmberSceneTransitionRunner(scenes);
                fsm.OnSceneTransitionAsync = request => SceneCoordinator.WrapTransitionAsync(request, () => runner.RunAsync(request));
                var operation = fsm.RequestInPlace<InPlaceHost>();
                yield return PumpUntil(operation.Completion);
                Assert.That(operation.WhenPrepared.Result.Status, Is.EqualTo(EmberTransitionStatus.Completed));
                Assert.That(operation.WhenRunning.Result.Status, Is.EqualTo(EmberTransitionStatus.Completed));
                Assert.That(operation.WhenInteractive.IsCompleted, Is.False);
                Assert.That(session.State, Is.EqualTo(EUICurtainState.Covered));
                Assert.That(scenes.OldLoaded && !scenes.NewLoaded, Is.True);
                Time.timeScale = previous;
                yield return PumpUntil(session.RevealAsync().AsTask());
                Assert.That(operation.CanInteract, Is.True);
            }
            finally { session?.Dispose(); Time.timeScale = previous; }
        }

        [UnityTest]
        public IEnumerator ManualCurtain_DisposeDuringOpenSettlesWaitAndReleasesOwnership()
        {
            var session = _ui.BeginCurtain(_def);
            var covered = session.Covered.AsTask();
            session.Dispose();
            yield return PumpUntil(covered);
            Assert.That(session.Covered.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(covered.Exception?.InnerException, Is.InstanceOf<OperationCanceledException>());
            for (int i = 0; i < 3; i++) { Pump(); yield return null; }
            Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
            Assert.That(typeof(EUIManager).GetField("_curtainSession", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_ui), Is.Null);
        }

        [UnityTest]
        public IEnumerator ManualCurtain_DestroyedViewSettlesRevealAndOwner()
        {
            var session = _ui.BeginCurtain(_def);
            yield return PumpUntil(session.Covered.AsTask());
            Object.DestroyImmediate(_pageObject);
            yield return null;
            Assert.That(session.State, Is.EqualTo(EUICurtainState.Released));
            Assert.That(session.RevealFinished.Status.IsCompleted(), Is.True);
            session.Dispose();
        }

        [UnityTest]
        public IEnumerator RebirthTiming_CommitThenReveal_ControlsRemainOwnedByBusiness()
        {
            AddRealBlocks();
            float previous = Time.timeScale;
            var session = _ui.BeginCurtain(_def, options: new EUICurtainOptions {
                EnterDuration = 0.75f, ExitDuration = 0.6666667f,
                SkipFakeProgress = true, SkipCustomTransition = true
            });
            try
            {
                yield return PumpUntil(session.Covered.AsTask());
                Time.timeScale = 0f; // recovery owns its internal pause
                var state = new InPlaceHost { Prepare = request => UniTask.CompletedTask };
                var fsm = new EmberStateMachine(); fsm.Register(state); fsm.Start<InPlaceHost>();
                var scenes = new Scenes();
                var runner = new EmberSceneTransitionRunner(scenes);
                fsm.OnSceneTransitionAsync = context => SceneCoordinator.WrapTransitionAsync(context, () => runner.RunAsync(context));
                var operation = fsm.RequestInPlace<InPlaceHost>();
                yield return PumpUntil(operation.Completion);
                Assert.That(operation.Completion.Result.Status, Is.EqualTo(EmberTransitionStatus.Completed));
                Assert.That(operation.WhenPrepared.IsCompleted && operation.WhenRunning.IsCompleted, Is.True);
                Assert.That(operation.WhenInteractive.IsCompleted, Is.False);
                Assert.That(session.State, Is.EqualTo(EUICurtainState.Covered));
                Time.timeScale = 1f; // recovery can release before presentation finishes
                float elapsed = 0f;
                while (elapsed < 0.2f) { Pump(); yield return null; elapsed += Time.deltaTime; }
                var reveal = session.RevealAsync().AsTask();
                bool actionStarted = false, controlsAllowed = false, revealBeforeControl = false;
                while (elapsed < 0.5f + 0.53333336f)
                {
                    Pump(); yield return null; elapsed += Time.deltaTime;
                    if (elapsed >= 0.5f) actionStarted = true;
                    if (reveal.IsCompleted && elapsed < 1f)
                    {
                        revealBeforeControl = true;
                        Assert.That(controlsAllowed, Is.False);
                        Assert.That(actionStarted, Is.True);
                    }
                }
                controlsAllowed = true;
                Assert.That(actionStarted && controlsAllowed, Is.True);
                Assert.That(revealBeforeControl, Is.True, "揭幕已完成时，复生动作仍须独立持有控制。");
                Assert.That(reveal.IsCompletedSuccessfully, Is.True);
                yield return PumpUntil(operation.WhenInteractive);
                Assert.That(operation.CanInteract, Is.True);
                Assert.That(scenes.OldLoaded, Is.True); Assert.That(scenes.NewLoaded, Is.False);
            }
            finally { session.Dispose(); Time.timeScale = previous; }
        }

        [UnityTest]
        public IEnumerator SessionOptions_AppliedBeforeInit_AndSkipCustomTimers()
        {
            AddRealBlocks();
            _page.SetTransition(false, true, false, true, 0f, 0f);
            var logic = new OptionsProbe();
            Set(_page, "_logic", logic);
            var session = _ui.BeginCurtain(_def, options: new EUICurtainOptions {
                EnterDuration = 0f, ExitDuration = 0f, SkipFakeProgress = true, SkipCustomTransition = true
            });
            yield return PumpUntil(session.Covered.AsTask());
            Assert.That(logic.SkippedAtInit, Is.True);
            yield return PumpUntil(session.RevealAsync().AsTask());
            Assert.That(logic.CustomCalls, Is.Zero);
            Assert.That(logic.Disposed, Is.True);
        }

        private sealed class OptionsProbe : EUILogic
        {
            public bool SkippedAtInit, Disposed;
            public int CustomCalls;
            public override void OnResetDefault() { base.OnResetDefault(); SkipFakeProgress = false; }
            public override void OnInit() { SkippedAtInit = SkipFakeProgress; }
            public override UniTask OnCustomEnter() { CustomCalls++; return UniTask.CompletedTask; }
            public override UniTask OnCustomExit() { CustomCalls++; return UniTask.CompletedTask; }
            public override void OnDispose() { Disposed = true; }
        }

        [UnityTest]
        public IEnumerator RealBlocks_UserPauseFreezesBothDirections_DespiteInternalPause()
        {
            var block = AddRealBlocks();
            float previous = Time.timeScale;
            var session = _ui.BeginCurtain(_def, options: new EUICurtainOptions { EnterDuration = 0.3f, ExitDuration = 0.2f });
            try
            {
                Time.timeScale = 0f;
                for (int i = 0; i < 3; i++) { Pump(); yield return null; }
                Assert.That(block.HasActiveBlocks, Is.True);
                var rect = (RectTransform)block.transform.GetChild(0);
                session.SetPaused(true);
                var position = rect.anchoredPosition;
                var scale = rect.localScale;
                float until = Time.realtimeSinceStartup + 0.15f;
                while (Time.realtimeSinceStartup < until) { Pump(); yield return null; }
                Assert.That(rect.anchoredPosition, Is.EqualTo(position));
                Assert.That(rect.localScale, Is.EqualTo(scale));
                Assert.That(session.State, Is.EqualTo(EUICurtainState.Covering));
                session.SetPaused(false);
                yield return PumpUntil(session.Covered.AsTask());
                Assert.That(session.State, Is.EqualTo(EUICurtainState.Covered));
                // Slow business never triggers automatic reveal.
                for (int i = 0; i < 5; i++) { Pump(); yield return null; }
                Assert.That(session.State, Is.EqualTo(EUICurtainState.Covered));
                var reveal = session.RevealAsync().AsTask();
                for (int i = 0; i < 2; i++) { Pump(); yield return null; }
                session.SetPaused(true); position = rect.anchoredPosition; scale = rect.localScale;
                until = Time.realtimeSinceStartup + 0.15f;
                while (Time.realtimeSinceStartup < until) { Pump(); yield return null; }
                Assert.That(rect.anchoredPosition, Is.EqualTo(position));
                Assert.That(rect.localScale, Is.EqualTo(scale));
                Assert.That(reveal.IsCompleted, Is.False);
                session.SetPaused(false);
                yield return PumpUntil(reveal);
                Assert.That(reveal.IsCompletedSuccessfully, Is.True);
            }
            finally { session.Dispose(); Time.timeScale = previous; }
        }

        [UnityTest]
        public IEnumerator RealBlocks_CancelDuringPausedEnterSettlesAndCleans()
        {
            var block = AddRealBlocks();
            var session = _ui.BeginCurtain(_def, options: new EUICurtainOptions { InitiallyPaused = true });
            for (int i = 0; i < 3; i++) { Pump(); yield return null; }
            Assert.That(block.HasActiveBlocks, Is.True);
            session.Cancel();
            Assert.That(session.Covered.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(block.HasActiveBlocks, Is.False);
            Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RealBlocks_DestroyDuringEnterSettlesCovered()
        {
            AddRealBlocks();
            var session = _ui.BeginCurtain(_def, options: new EUICurtainOptions { InitiallyPaused = true });
            for (int i = 0; i < 3; i++) { Pump(); yield return null; }
            Object.DestroyImmediate(_pageObject);
            for (int i = 0; i < 5 && session.State != EUICurtainState.Released; i++) { Pump(); yield return null; }
            Assert.That(session.Covered.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
        }

        [UnityTest]
        public IEnumerator RealBlocks_CancelRevealIgnoresPauseAndReleases()
        {
            var block = AddRealBlocks();
            var session = _ui.BeginCurtain(_def, options: new EUICurtainOptions { EnterDuration = 0.05f });
            yield return PumpUntil(session.Covered.AsTask());
            session.SetPaused(true);
            using var cancellation = new CancellationTokenSource();
            var reveal = session.RevealAsync(cancellation.Token).AsTask();
            Pump(); yield return null;
            cancellation.Cancel();
            yield return PumpUntil(reveal);
            Assert.That(session.State, Is.EqualTo(EUICurtainState.Released));
            Assert.That(block == null || !block.HasActiveBlocks, Is.True);
            Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
        }

        [UnityTest]
        public IEnumerator OldOwnerLateCompletionCannotCloseReplacementCurtain()
        {
            var oldRelease = new UniTaskCompletionSource();
            bool entered = false;
            var oldTask = _ui.RunWithLoadingAsync(_def, null, async () => { entered = true; await oldRelease.Task; }).AsTask();
            for (int i = 0; i < 100 && !entered; i++) { Pump(); yield return null; }
            Assert.That(entered, Is.True);
            var old = (EUICurtainSession)typeof(EUIManager).GetField("_curtainSession", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_ui);
            old.Dispose();
            yield return null;
            _pageObject = new GameObject("Replacement", typeof(RectTransform), typeof(CanvasGroup), typeof(Canvas));
            _page = new EUIPage(_pageObject);
            SeedPreloaded();
            var replacement = _ui.BeginCurtain(_def);
            yield return PumpUntil(replacement.Covered.AsTask());
            oldRelease.TrySetResult();
            yield return PumpUntil(oldTask);
            Assert.That(oldTask.IsFaulted, Is.True);
            Assert.That(oldTask.Exception, Is.Not.Null);
            old.Cancel(); old.SetPaused(true);
            Assert.That(replacement.State, Is.EqualTo(EUICurtainState.Covered));
            Assert.That(replacement.IsPaused, Is.False);
            Assert.That(_page.IsOpened, Is.True);
            yield return PumpUntil(replacement.RevealAsync().AsTask());
        }

        [UnityTest]
        public IEnumerator RealBlocks_ScaledClockIsExplicitOptIn()
        {
            AddRealBlocks();
            float previous = Time.timeScale;
            Time.timeScale = 0f;
            var session = _ui.BeginCurtain(_def, options: new EUICurtainOptions { UseScaledTime = true, EnterDuration = 0.08f, ExitDuration = 0.05f });
            try
            {
                for (int i = 0; i < 5; i++) { Pump(); yield return null; }
                Assert.That(session.Covered.Status, Is.EqualTo(UniTaskStatus.Pending));
                Time.timeScale = 1f;
                yield return PumpUntil(session.Covered.AsTask());
                yield return PumpUntil(session.RevealAsync().AsTask());
            }
            finally { session.Dispose(); Time.timeScale = previous; }
        }

        private Ember.UIExtension.EUITransitionBlock AddRealBlocks()
        {
            var go = new GameObject("Blocks", typeof(RectTransform));
            go.transform.SetParent(_pageObject.transform, false);
            var block = go.AddComponent<Ember.UIExtension.EUITransitionBlock>();
            JsonUtility.FromJsonOverwrite("{\"_autoGridSize\":false,\"_fixedColumns\":3}", block);
            _page.SetTransition(false, true, false, false, 0f, 0f);
            return block;
        }

        [UnityTest]
        public IEnumerator ResourceException_SettlesCoverAndDoesNotPoisonQueue()
        {
            ClearPreloaded();
            var provider = new DeferredProvider { ThrowOnLoad = true };
            _engine.ResourceProvider = provider;
            var failed = _ui.BeginCurtain(_def);
            Pump(); yield return null;
            Assert.That(failed.Covered.Status, Is.EqualTo(UniTaskStatus.Faulted));
            provider.ThrowOnLoad = false;
            var next = _ui.BeginCurtain(_def);
            Pump(); provider.Callbacks[0](_pageObject);
            yield return PumpUntil(next.Covered.AsTask());
            yield return PumpUntil(next.RevealAsync().AsTask());
        }

        [UnityTest]
        public IEnumerator CancelInPageCreated_DoesNotRouteOrLeakUninitializedLogic()
        {
            var session = _ui.BeginCurtain(_def);
            var logic = new OptionsProbe();
            Action<EUIPage> created = page => { Set(page, "_logic", logic); session.Cancel(); };
            EUIManager.OnPageCreated += created;
            try
            {
                Pump(); yield return null; Pump();
                Assert.That(session.Covered.Status, Is.EqualTo(UniTaskStatus.Canceled));
                Assert.That(_engine.ActivePages.Count, Is.Zero);
                Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
                Assert.That(logic.Disposed, Is.True);
            }
            finally { EUIManager.OnPageCreated -= created; }
        }

        [UnityTest]
        public IEnumerator DuplicateAndLateResourceCallbacks_CannotRouteSecondPage()
        {
            ClearPreloaded();
            var provider = new DeferredProvider(); _engine.ResourceProvider = provider;
            var old = _ui.BeginCurtain(_def); Pump(); old.Cancel();
            var current = _ui.BeginCurtain(_def); Pump();
            provider.Callbacks[1](_pageObject);
            yield return PumpUntil(current.Covered.AsTask());
            provider.Callbacks[0](_pageObject); // late cancelled acquisition
            provider.Callbacks[1](_pageObject); // duplicate notification, not a second acquisition
            Pump(); yield return null; Pump();
            Assert.That(_engine.ActivePages.Count, Is.EqualTo(1));
            Assert.That(current.State, Is.EqualTo(EUICurtainState.Covered));
            Assert.That(provider.Releases, Is.EqualTo(1));
            yield return PumpUntil(current.RevealAsync().AsTask());
        }

        private void ClearPreloaded() => ((System.Collections.IDictionary)typeof(EUIManager)
            .GetField("_preloads", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_ui)).Clear();

        private void SeedPreloaded()
        {
            var type = typeof(EUIManager).GetNestedType("PreloadRequest", BindingFlags.NonPublic);
            var request = Activator.CreateInstance(type, true);
            type.GetField("Path").SetValue(request, _def.PrefabPath);
            type.GetField("Page").SetValue(request, _page);
            type.GetField("Ready").SetValue(request, true);
            ((IDictionary)typeof(EUIManager).GetField("_preloads", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_ui))[_def.PrefabPath] = request;
        }

        [UnityTest]
        public IEnumerator ExternalClose_SettlesOwnerInsteadOfLeavingCoveredHandle()
        {
            var session = _ui.BeginCurtain(_def);
            yield return PumpUntil(session.Covered.AsTask());
            _ui.ClosePage(_page);
            Assert.That(session.RevealFinished.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(_engine.ActivePages.Count, Is.Zero);
            Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
        }

        [UnityTest]
        public IEnumerator ThrowingCancellationAndEffectCleanup_StillReleasesPageAndTasks()
        {
            _pageObject.AddComponent<ThrowingCleanupEffect>();
            _page.SetTransition(false, true, false, false, 0f, 0f);
            var session = _ui.BeginCurtain(_def);
            yield return PumpUntil(session.Covered.AsTask());
            Assert.DoesNotThrow(session.Cancel);
            Assert.That(session.RevealFinished.Status, Is.EqualTo(UniTaskStatus.Faulted));
            Assert.That(_engine.ActivePages.Count, Is.Zero);
            Assert.That(_engine.PageContext.FindOpenedPage(_def), Is.Null);
            Assert.That(_pageObject == null || !_pageObject.activeSelf, Is.True);
            Assert.DoesNotThrow(session.Dispose);
        }

        [UnityTest]
        public IEnumerator ExternalViewEngineClose_SettlesOwnerWithoutWaitingForDelayedDestroy()
        {
            var session = _ui.BeginCurtain(_def);
            yield return PumpUntil(session.Covered.AsTask());
            _engine.ClosePage(_page);
            Pump(); yield return null; Pump(); yield return null;
            Assert.That(session.RevealFinished.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(_engine.ActivePages.Count, Is.Zero);
        }

        public sealed class ThrowingCleanupEffect : MonoBehaviour, IEUIControlledTransitionEffect
        {
            public bool HasActiveBlocks => true;
            public UniTask PlayEnterAsync(EUITransitionPlayback playback, float duration = -1f)
            {
                playback.Cancellation.Register(() => throw new InvalidOperationException("cancel cleanup failed"));
                return UniTask.CompletedTask;
            }
            public UniTask PlayExitAsync(EUITransitionPlayback playback, float duration = -1f) => UniTask.CompletedTask;
            public UniTask PlayEnterAsync(float duration = -1f) => UniTask.CompletedTask;
            public UniTask PlayExitAsync(float duration = -1f) => UniTask.CompletedTask;
            public void HideAllImmediate() => throw new InvalidOperationException("effect cleanup failed");
        }

        private sealed class DeferredProvider : IEUIResourceProvider
        {
            public bool ThrowOnLoad;
            public int Releases;
            public readonly System.Collections.Generic.List<Action<GameObject>> Callbacks = new();
            public void LoadPrefabAsync(string path, Action<GameObject> callback)
            {
                if (ThrowOnLoad) throw new InvalidOperationException("provider failure");
                Callbacks.Add(callback);
            }
            public void Release(string path) { Releases++; }
        }

        private sealed class InPlaceHost : EmberGameState, IEmberInPlaceState
        {
            public Func<SceneTransitionContext, UniTask> Prepare;
            public bool Preparing;
            public int Enters, Commits;
            public override string ScenePath => "old";
            public override TransitionDescriptor[] GetEdges() => new[] { new TransitionDescriptor(typeof(InPlaceHost), "replace") };
            public override void OnEnter(object args) => Enters++;
            public UniTask PrepareInPlaceAsync(SceneTransitionContext request) { Preparing = true; return Prepare(request); }
            public void CommitInPlace(SceneTransitionContext request) => Commits++;
            public UniTask AbortInPlaceAsync(SceneTransitionContext request) => UniTask.CompletedTask;
        }

        private EmberStateMachine Build(Scenes scenes, Func<SceneTransitionContext, UniTask> prepare)
        {
            var fsm = new EmberStateMachine();
            fsm.Register(new Origin()); fsm.Register(new Destination { Prepare = prepare });
            fsm.Start<Origin>();
            var runner = new EmberSceneTransitionRunner(scenes);
            fsm.OnSceneTransitionAsync = context => SceneCoordinator.WrapTransitionAsync(context, () => runner.RunAsync(context));
            return fsm;
        }

        private IEnumerator PumpUntil(Task task)
        {
            float deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline && !task.IsCompleted) { Pump(); yield return null; }
            Assert.That(task.IsCompleted, Is.True, "转场/遮罩清理未在 4 秒内完成。");
        }

        private void Pump() { ((IEmberUpdate)_ui).Update(); ((IEmberUpdate)_engine).Update(); }
        private static void Set(object target, string name, object value)
            => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private sealed class Origin : EmberGameState
        {
            public override string ScenePath => "old";
            public override TransitionDescriptor[] GetEdges() => new[] { new TransitionDescriptor(typeof(Destination), "next") };
        }
        private sealed class Destination : EmberGameState
        {
            public Func<SceneTransitionContext, UniTask> Prepare;
            public override string ScenePath => "next";
            public override UniTask PrepareEnterAsync(SceneTransitionContext context) => Prepare(context);
        }
        private sealed class Scenes : IEmberTransitionScenes
        {
            public bool OldLoaded = true, NewLoaded;
            public bool IsSceneLoaded(string scene) => scene == "old" ? OldLoaded : NewLoaded;
            public UniTask<EmberTransitionSceneLoad> LoadForTransitionAsync(string scene, CancellationToken cancellation)
            { NewLoaded = true; return UniTask.FromResult(new EmberTransitionSceneLoad(true)); }
            public UniTask UnloadForTransitionAsync(string scene)
            { if (scene == "old") OldLoaded = false; else NewLoaded = false; return UniTask.CompletedTask; }
            public void SetCurrentScene(string scene) { }
        }
    }
}
