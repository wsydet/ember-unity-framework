using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using Ember.UI;
using System.Reflection;
using Ember.Core;
using NUnit.Framework;
using UnityEngine.TestTools;
using D = Ember.Core.EmberDiagnostics;

namespace Ember.RuntimeBlueprint.Tests
{
    public sealed class EmberDiagnosticTests
    {
        private const int KEY = -876012;

        [SetUp]
        public void Begin()
        {
            D.Reset(true);
            D.Collect(true);
        }

        [TearDown]
        public void End()
        {
            D.Reset(false);
            EmberEventBus.ClearSubscribers(KEY);
        }

        private sealed class Probe : IEmberManager
        {
            public static Probe Instance => null;
            internal bool Fail;
            public void Init() { if (Fail) throw new Exception("diagnosis probe"); }
            public void Destroy() { }
        }

        [Test]
        public void LateReaderSeesRollbackThenCleanRestart()
        {
            var managers = new EmberManagerCollector();
            var second = new Probe { Fail = true };
            var batch = new List<(IEmberManager, int)> { (new Probe(), 0), (second, 1) };
            LogAssert.Expect(UnityEngine.LogType.Error, new Regex("Error initializing manager Probe: diagnosis probe"));
            Assert.Throws<Exception>(() => managers.InitializeCollected(batch));
            managers.DestroyAll();
            using var panel = new EmberDiagnosticPanel();
            panel.Read(new EmberSnapshot());
            Assert.IsTrue(panel.Rows.Any(s => s.Contains("InitFailed") && s.Contains("diagnosis probe")));
            Assert.AreEqual(2, panel.Rows.Count(s => s.Contains("Destroyed")));
            TestContext.WriteLine(string.Join("\n", D.Startup.Rows));
            D.Reset(true);
            second.Fail = false;
            managers.InitializeCollected(batch);
            panel.Read(new EmberSnapshot());
            Assert.AreEqual(2, panel.Rows.Count(s => s.Contains("Initialized")));
            Assert.IsFalse(panel.Rows.Any(s => s.Contains("Failed")));
            TestContext.WriteLine(string.Join("\n", D.Startup.Rows));
            managers.DestroyAll();
        }

        [Test]
        public void PostErrorAndRemoval()
        {
            using var sub = EmberEventBus.Subscribe<int>(KEY, _ => throw new InvalidOperationException("expected"));
            EmberEventBus.PostNext(KEY, 1);
            Assert.AreEqual((1, 1), EmberEventBus.Observe()[KEY]);
            Assert.Throws<InvalidOperationException>(EmberEventBus.FlushPostQueue);
            Assert.AreEqual((1, 0), EmberEventBus.Observe()[KEY]);
            var row = D.Events[KEY];
            Assert.AreEqual((1L, 1L, 1L, 1L), (row.Sent, row.Posted, row.Consumed, row.Failed));
            StringAssert.Contains("expected", D.Errors.Rows.Single());
            sub.Dispose();
            Assert.IsFalse(EmberEventBus.Observe().ContainsKey(KEY));
        }

        [Test]
        public void ExternalRevealAndStaleCompletion()
        {
            var op = new EmberTransitionOperation(307, default);
            var owner = op.HoldPresentation();
            op.MarkPrepared();
            Assert.IsTrue(op.BeginCommit());
            op.MarkRunning();
            op.Finish(EmberTransitionStatus.Completed);
            Assert.IsTrue(op.Completion.IsCompleted);
            Assert.IsFalse(op.CanInteract);
            StringAssert.Contains("等待展示所有者", D.Scenes.Rows.Last());
            owner.Complete();
            Assert.IsTrue(op.CanInteract);
            StringAssert.Contains("可交互", D.Scenes.Rows.Last());
            TestContext.WriteLine(string.Join("\n", D.Scenes.Rows));
            var stale = new EmberTransitionOperation(308, default);
            D.Reset(true);
            stale.Finish(EmberTransitionStatus.Cancelled);
            Assert.IsEmpty(D.Scenes.Rows);
            Assert.Positive(D.Missed);
        }

        [Test]
        public void OverflowAndOff()
        {
            for (int i = 0; i < 300; i++)
            {
                D.Event(i);
                D.Startup.Add("sample");
            }
            Assert.AreEqual(44, D.Startup.Lost);
            Assert.AreEqual(44, D.Missed);
            D.Collect(false);
            using var token = EmberEventBus.Subscribe<int>(KEY, _ => { });
            EmberEventBus.OnNext(KEY, 1);
            Assert.IsEmpty(D.Events);
            Assert.AreEqual(256, D.Startup.Rows.Count);
        }

        private sealed class BrokenError : Exception
        {
            public override string Message => throw new InvalidOperationException("secondary");
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void FailurePreservesExceptionAndInterval(int restart)
        {
            var error = new BrokenError();
            using var token = EmberEventBus.Subscribe<int>(KEY, _ =>
            {
                if (restart > 0) D.Collect(false);
                if (restart > 1) D.Collect(true);
                throw error;
            });
            EmberEventBus.PostNext(KEY, 42);
            EmberEventBus.PostNext(KEY, 43);
            Assert.AreSame(error, Assert.Throws<BrokenError>(EmberEventBus.FlushPostQueue));
            Assert.AreEqual(restart == 0 ? 1 : 0, D.Errors.Rows.Count);
            Assert.AreEqual(restart == 0 ? 1 : 0, D.Dropped);
        }

        [Test]
        public void PrivateRecorderLeavesSharedRecorderAlone()
        {
            var shared = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            bool wasEnabled = shared.enabled;
            try
            {
                shared.enabled = false;
                D.Collect(true);
                using (new D.Measure("test")) GC.KeepAlive(new byte[512]);
                Assert.IsFalse(shared.enabled);
                Assert.IsTrue(D.AllocationAvailable);
                Assert.Positive(D.Samples["test"].MaxAllocations);
                shared.enabled = true;
                D.Collect(false);
                D.Collect(true);
                using (new D.Measure("test")) GC.KeepAlive(new byte[512]);
                Assert.IsTrue(shared.enabled);
            }
            finally { shared.enabled = wasEnabled; }
        }

        private sealed class Module : IEmberModule
        {
            public void OnInit() => throw new Exception("module probe");
            public void OnDestroy() { }
            public void ResetModuleData() { }
        }

        [Test]
        public void ModuleFailureRecordsRollback()
        {
            const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
            var collector = new EmberModuleCollector();
            var map = (Dictionary<int, List<EmberModuleCollector.ModuleEntry>>)typeof(EmberModuleCollector)
                .GetField("_phaseMap", FLAGS).GetValue(collector);
            map.Add(99, new List<EmberModuleCollector.ModuleEntry> { new(new Module(), 99) });
            typeof(EmberModuleCollector).GetField("_scanned", FLAGS).SetValue(collector, true);
            LogAssert.Expect(UnityEngine.LogType.Error, new Regex("Error initializing module Module: module probe"));
            Assert.Throws<Exception>(() => collector.InitPhase(99));
            Assert.IsTrue(D.Startup.Rows.Any(s => s.Contains("InitFailed")));
            StringAssert.Contains("Rollback", D.Startup.Rows.Last());
        }

        private sealed class Loader : IEUIResourceProvider
        {
            internal Action<UnityEngine.GameObject> Complete;
            public void LoadPrefabAsync(string path, Action<UnityEngine.GameObject> callback) => Complete = callback;
            public void Release(string path) { }
        }

        [Test]
        public void PreloadFailureRetryAndReady()
        {
            const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
            var ui = new EUIManager();
            var provider = new Loader();
            var engine = new EUIViewEngine { ResourceProvider = provider };
            var root = new UnityEngine.GameObject("preload", typeof(UnityEngine.RectTransform));
            try
            {
                typeof(EUIViewEngine).GetField("_uiRoot", FLAGS).SetValue(engine, root.transform);
                typeof(EUIManager).GetField("_viewEngine", FLAGS).SetValue(ui, engine);
                typeof(EUIManager).GetField("_initialized", FLAGS).SetValue(ui, true);
                var page = new EUIPageDef("ef3/sample", 0, PageType.MainPage);
                ui.PreloadPage(page);
                Assert.IsTrue(EmberDiagnosticPanel.Requests(ui).Any(s => s.Contains("预加载 等待")));
                LogAssert.Expect(UnityEngine.LogType.Error, new Regex("预加载失败: ef3/sample"));
                provider.Complete(null);
                Assert.IsFalse(EmberDiagnosticPanel.Requests(ui).Any(s => s.Contains("ef3/sample")));
                ui.PreloadPage(page);
                provider.Complete(root);
                ((Queue<Action>)typeof(EUIViewEngine).GetField("_pendingOperations", FLAGS).GetValue(engine)).Dequeue()();
                Assert.IsTrue(EmberDiagnosticPanel.Requests(ui).Any(s => s.Contains("预加载 就绪")));
                var taken = typeof(EUIManager).GetMethod("TakePreloadedPage", FLAGS).Invoke(ui, new object[] { page.PrefabPath, null });
                Assert.NotNull(taken);
                Assert.IsFalse(EmberDiagnosticPanel.Requests(ui).Any(s => s.Contains("ef3/sample")));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void DistinctPauseAndHiddenScope()
        {
            var life = new EmberLifetime();
            life.MarkReady();
            var source = new EmberSources { Life = life, Fsm = new EmberStateMachine() };
            using var session = new EmberSession(() => source);
            Assert.AreEqual("未开始", life.OwnerStatus);
            EmberSession.PublishPauseReasons(life, new[]
            {
                new EmberPauseReason(EmberPauseSource.User, "menu", "manual"),
                new EmberPauseReason(EmberPauseSource.Internal, "transaction", "wait")
            });
            using var panel = new EmberDiagnosticPanel { Tab = 1 };
            panel.Read(session.Capture());
            Assert.IsTrue(panel.Rows.Any(s => s.Contains("User") && s.Contains("manual")));
            Assert.IsTrue(panel.Rows.Any(s => s.Contains("Internal") && s.Contains("wait")));
            D.Reset(true);
            using (var fresh = new EmberSession(() => source)) Assert.IsNull(fresh.Capture().Reasons);
            life.BeginStop(EmberStopReason.Quit);
            panel.Read(session.Capture());
            Assert.IsFalse(panel.Rows.Any(s => s.Contains("transaction")));
            var window = UnityEngine.ScriptableObject.CreateInstance<EmberBlueprintWindow>();
            try
            {
                const BindingFlags FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
                var apply = typeof(EmberBlueprintWindow).GetMethod("ApplyScope", FLAGS);
                var field = typeof(EmberBlueprintWindow).GetField("_session", FLAGS);
                apply.Invoke(window, new object[] { "fixture" });
                var old = (EmberSession)field.GetValue(window);
                apply.Invoke(window, new object[] { null });
                Assert.IsTrue(old.Disposed);
                Assert.IsNull(field.GetValue(window));
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void Cost()
        {
            using var token = EmberEventBus.Subscribe<int>(KEY, _ => { });
            foreach (bool enabled in new[] { false, true })
            {
                D.Collect(enabled);
                var sw = new Stopwatch();
                for (int run = 0; run < 4; run++)
                {
                    sw.Restart();
                    for (int i = 0; i < 10000; i++)
                        using (new D.Measure("event")) EmberEventBus.OnNext(KEY, i);
                    sw.Stop();
                    if (run > 0) TestContext.WriteLine($"details={enabled} ×10000 {sw.Elapsed.TotalMilliseconds:F4} ms");
                }
                if (!enabled) { Assert.IsEmpty(D.Samples); continue; }
                Assert.AreEqual(40000, D.Samples["event"].Count);
                using (new D.Measure("control")) GC.KeepAlive(new byte[1024]);
                if (D.AllocationAvailable) Assert.Positive(D.Samples["control"].MaxAllocations);
                TestContext.WriteLine($"allocated={D.AllocationAvailable}, event GC.Alloc={D.Samples["event"].Allocations}, control={D.Samples["control"].MaxAllocations}");
            }
        }
    }
}
